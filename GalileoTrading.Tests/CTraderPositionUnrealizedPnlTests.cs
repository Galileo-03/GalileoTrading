using System.IO;
using Google.Protobuf;
using GalileoTrading.Models;
using GalileoTrading.Services;

namespace GalileoTrading.Tests;

public sealed class CTraderPositionUnrealizedPnlTests
{
    [Fact]
    public void CreateRequest_UsesDocumentedReadOnlyPayloadAndAccountId()
    {
        ProtoMessage request = CTraderPositionUnrealizedPnlProtocol.CreateRequest(42);

        Assert.Equal(2187u, request.PayloadType);
        Assert.Equal(new byte[] { 0x10, 0x2a }, request.Payload.ToByteArray());
    }

    [Fact]
    public void ParseResponse_ReadsMoneyDigitsAndPreservesRawPositionAmounts()
    {
        ProtoMessage message = CreateResponse(42, 2,
            (7, 12_345, -555),
            (8, 0, 0));

        CTraderPositionUnrealizedPnlResponse response = CTraderPositionUnrealizedPnlProtocol.ParseResponse(message);

        Assert.Equal(42, response.AccountId);
        Assert.Equal(2u, response.MoneyDigits);
        Assert.Collection(response.Positions,
            first =>
            {
                Assert.Equal(7, first.PositionId);
                Assert.Equal(12_345, first.GrossUnrealizedPnlRaw);
                Assert.Equal(-555, first.NetUnrealizedPnlRaw);
            },
            second =>
            {
                Assert.Equal(8, second.PositionId);
                Assert.Equal(0, second.GrossUnrealizedPnlRaw);
                Assert.Equal(0, second.NetUnrealizedPnlRaw);
            });
    }

    [Fact]
    public void ParseResponse_RejectsMissingRequiredMoneyDigits()
    {
        byte[] payload = [0x10, 0x2a];
        var message = new ProtoMessage
        {
            PayloadType = CTraderPositionUnrealizedPnlProtocol.ResponsePayloadType,
            Payload = ByteString.CopyFrom(payload)
        };

        InvalidDataException exception = Assert.Throws<InvalidDataException>(
            () => CTraderPositionUnrealizedPnlProtocol.ParseResponse(message));

        Assert.Contains("MoneyDigits", exception.Message);
    }

    [Fact]
    public void Mapper_MatchesByPositionIdAndConvertsBothPnlValuesUsingMoneyDigits()
    {
        OpenPosition[] openPositions = [CreatePosition(8), CreatePosition(7)];
        CTraderPositionUnrealizedPnlResponse response = CTraderPositionUnrealizedPnlProtocol.ParseResponse(
            CreateResponse(42, 2, (7, 12_345, -555), (8, 0, 0)));

        PositionUnrealizedPnlMapping mapping = CTraderPositionUnrealizedPnlMapper.Map(42, openPositions, response);

        Assert.True(mapping.IsAvailable);
        Assert.Equal(123.45m, mapping.Positions[1].GrossUnrealizedPnl);
        Assert.Equal(-5.55m, mapping.Positions[1].NetUnrealizedPnl);
        Assert.Equal(0m, mapping.Positions[0].GrossUnrealizedPnl);
        Assert.Equal(0m, mapping.Positions[0].NetUnrealizedPnl);
        Assert.True(mapping.Positions.All(position => position.UnrealizedPnlIsAvailable));
        Assert.Equal(12_345, mapping.Positions[1].GrossUnrealizedPnlRaw);
        Assert.Equal(2u, mapping.Positions[1].UnrealizedPnlMoneyDigits);
        Assert.Equal(123.45m, mapping.GrossTotal);
        Assert.Equal(-5.55m, mapping.NetTotal);
    }

    [Fact]
    public void Mapper_MarksWholeSnapshotUnavailableForMissingDuplicateAndUnexpectedIds()
    {
        OpenPosition[] openPositions = [CreatePosition(7), CreatePosition(8)];
        CTraderPositionUnrealizedPnlResponse response = CTraderPositionUnrealizedPnlProtocol.ParseResponse(
            CreateResponse(42, 2, (7, 100, 50), (7, 101, 51), (99, 200, 150)));

        PositionUnrealizedPnlMapping mapping = CTraderPositionUnrealizedPnlMapper.Map(42, openPositions, response);

        Assert.False(mapping.IsAvailable);
        Assert.Null(mapping.GrossTotal);
        Assert.Null(mapping.NetTotal);
        Assert.Equal(1, mapping.MissingPositionCount);
        Assert.Equal(1, mapping.DuplicatePositionIdCount);
        Assert.Equal(1, mapping.UnexpectedPositionIdCount);
        Assert.All(mapping.Positions, position =>
        {
            Assert.False(position.UnrealizedPnlIsAvailable);
            Assert.Null(position.GrossUnrealizedPnl);
            Assert.Null(position.NetUnrealizedPnl);
            Assert.NotNull(position.UnrealizedPnlUnavailableReason);
        });
    }

    [Fact]
    public void Mapper_RejectsResponseForDifferentAccount()
    {
        PositionUnrealizedPnlMapping mapping = CTraderPositionUnrealizedPnlMapper.Map(
            42,
            [CreatePosition(7)],
            CTraderPositionUnrealizedPnlProtocol.ParseResponse(CreateResponse(43, 2, (7, 0, 0))));

        Assert.False(mapping.IsAvailable);
        Assert.Contains("AccountId", mapping.Status);
        Assert.Null(mapping.Positions[0].NetUnrealizedPnl);
    }

    [Fact]
    public void Mapper_RejectsMoneyDigitsOutsideDecimalScale()
    {
        PositionUnrealizedPnlMapping mapping = CTraderPositionUnrealizedPnlMapper.Map(
            42,
            [CreatePosition(7)],
            CTraderPositionUnrealizedPnlProtocol.ParseResponse(CreateResponse(42, 29, (7, 1, 1))));

        Assert.False(mapping.IsAvailable);
        Assert.Contains("MoneyDigits", mapping.Status);
        Assert.Null(mapping.Positions[0].GrossUnrealizedPnl);
    }

    [Fact]
    public void ConfirmedEmptyPositions_ReportsAvailableZeroTotals()
    {
        PositionUnrealizedPnlMapping mapping = CTraderPositionUnrealizedPnlMapper.ConfirmedEmpty();

        Assert.True(mapping.IsAvailable);
        Assert.Empty(mapping.Positions);
        Assert.Equal(0m, mapping.GrossTotal);
        Assert.Equal(0m, mapping.NetTotal);
        Assert.Contains("reconcile", mapping.Status);
    }

    [Fact]
    public void UnavailableResponse_DoesNotSubstituteZeroForPositionPnl()
    {
        PositionUnrealizedPnlMapping mapping = CTraderPositionUnrealizedPnlMapper.Unavailable(
            [CreatePosition(7)], "Timeout");

        Assert.False(mapping.IsAvailable);
        Assert.Null(mapping.GrossTotal);
        Assert.Null(mapping.NetTotal);
        Assert.Null(mapping.Positions[0].GrossUnrealizedPnl);
        Assert.Null(mapping.Positions[0].NetUnrealizedPnl);
        Assert.False(mapping.Positions[0].UnrealizedPnlIsAvailable);
    }

    [Fact]
    public void Mapper_RecordsLastSuccessfulUpdateAndPreservesItWhenTheNextReadFails()
    {
        DateTimeOffset updatedAtUtc = DateTimeOffset.Parse("2027-01-01T10:00:00Z");
        OpenPosition[] openPositions = [CreatePosition(7)];
        CTraderPositionUnrealizedPnlResponse response = CTraderPositionUnrealizedPnlProtocol.ParseResponse(
            CreateResponse(42, 2, (7, 100, -25)));

        PositionUnrealizedPnlMapping successful = CTraderPositionUnrealizedPnlMapper.Map(
            42, openPositions, response, updatedAtUtc);
        PositionUnrealizedPnlMapping unavailable = CTraderPositionUnrealizedPnlMapper.Unavailable(
            successful.Positions, "timeout");

        Assert.Equal(updatedAtUtc, successful.Positions[0].UnrealizedPnlUpdatedAtUtc);
        Assert.True(successful.Positions[0].UnrealizedPnlIsAvailable);
        Assert.False(unavailable.Positions[0].UnrealizedPnlIsAvailable);
        Assert.Null(unavailable.Positions[0].NetUnrealizedPnl);
        Assert.Equal(updatedAtUtc, unavailable.Positions[0].UnrealizedPnlUpdatedAtUtc);
    }

    [Fact]
    public void AccountMetrics_DeriveEquityFreeMarginAndMarginLevelFromCompleteInputs()
    {
        var account = new AccountSummary
        {
            Balance = 1_000m,
            BalanceIsAvailable = true,
            NetUnrealizedPnl = 125.25m,
            UnrealizedPnlIsAvailable = true,
            UsedMargin = 300m,
            UsedMarginIsAvailable = true
        };

        DerivedAccountSummaryMetrics metrics = AccountSummaryMetricsCalculator.Calculate(account);

        Assert.Equal(1_125.25m, metrics.Equity);
        Assert.Equal(825.25m, metrics.FreeMargin);
        Assert.True(metrics.FreeMarginIsEstimated);
        Assert.Equal(375.08333333333333333333333333m, metrics.MarginLevelPercent);
        Assert.Contains("Balance + Net", metrics.EquitySource);
        Assert.Contains("Equity −", metrics.FreeMarginSource);
    }

    [Fact]
    public void AccountMetrics_LeaveDerivedValuesNullWhenPnlOrUsedMarginIsUnavailable()
    {
        var account = new AccountSummary
        {
            Balance = 1_000m,
            BalanceIsAvailable = true,
            UsedMargin = 300m,
            UsedMarginIsAvailable = false,
            UnrealizedPnlIsAvailable = false
        };

        DerivedAccountSummaryMetrics metrics = AccountSummaryMetricsCalculator.Calculate(account);

        Assert.Null(metrics.Equity);
        Assert.Null(metrics.FreeMargin);
        Assert.Null(metrics.MarginLevelPercent);
    }

    private static OpenPosition CreatePosition(long positionId) => new(
        positionId, 17, "XAUUSD", "BUY", 100, 1_900m, null, null, 25m,
        DateTimeOffset.Parse("2027-01-01T10:00:00Z"));

    private static ProtoMessage CreateResponse(
        long accountId,
        uint moneyDigits,
        params (long PositionId, long GrossPnl, long NetPnl)[] values)
    {
        using var body = new MemoryStream();
        WriteInt64Field(body, 2, accountId);
        foreach (var value in values)
        {
            using var position = new MemoryStream();
            WriteInt64Field(position, 1, value.PositionId);
            WriteInt64Field(position, 2, value.GrossPnl);
            WriteInt64Field(position, 3, value.NetPnl);
            WriteBytesField(body, 3, position.ToArray());
        }
        WriteVarintField(body, 4, moneyDigits);

        return new ProtoMessage
        {
            PayloadType = CTraderPositionUnrealizedPnlProtocol.ResponsePayloadType,
            Payload = ByteString.CopyFrom(body.ToArray())
        };
    }

    private static void WriteInt64Field(Stream stream, int fieldNumber, long value)
    {
        WriteVarintField(stream, fieldNumber, unchecked((ulong)value));
    }

    private static void WriteBytesField(Stream stream, int fieldNumber, byte[] payload)
    {
        WriteVarint(stream, (ulong)(fieldNumber << 3 | 2));
        WriteVarint(stream, (ulong)payload.Length);
        stream.Write(payload);
    }

    private static void WriteVarintField(Stream stream, int fieldNumber, ulong value)
    {
        WriteVarint(stream, (ulong)(fieldNumber << 3));
        WriteVarint(stream, value);
    }

    private static void WriteVarint(Stream stream, ulong value)
    {
        while (value > 0x7f)
        {
            stream.WriteByte((byte)(value | 0x80));
            value >>= 7;
        }
        stream.WriteByte((byte)value);
    }
}
