using Google.Protobuf;

namespace GalileoTrading.Services;

public sealed record CTraderPositionUnrealizedPnlValue(long PositionId, long GrossUnrealizedPnlRaw, long NetUnrealizedPnlRaw);

public sealed record CTraderPositionUnrealizedPnlResponse(
    long AccountId,
    uint MoneyDigits,
    IReadOnlyList<CTraderPositionUnrealizedPnlValue> Positions);

public static class CTraderPositionUnrealizedPnlProtocol
{
    public const uint RequestPayloadType = 2187;
    public const uint ResponsePayloadType = 2188;

    public static ProtoMessage CreateRequest(long accountId)
    {
        if (accountId <= 0)
            throw new ArgumentOutOfRangeException(nameof(accountId));

        using var payloadStream = new MemoryStream();
        using (var output = new CodedOutputStream(payloadStream))
        {
            output.WriteTag(2, WireFormat.WireType.Varint);
            output.WriteInt64(accountId);
            output.Flush();
        }

        return new ProtoMessage
        {
            PayloadType = RequestPayloadType,
            Payload = ByteString.CopyFrom(payloadStream.ToArray())
        };
    }

    public static CTraderPositionUnrealizedPnlResponse ParseResponse(ProtoMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.PayloadType != ResponsePayloadType)
            throw new InvalidDataException($"Neočekávaný cTrader payload type {message.PayloadType}; očekáván {ResponsePayloadType}.");

        long? accountId = null;
        uint? moneyDigits = null;
        var positions = new List<CTraderPositionUnrealizedPnlValue>();
        using var input = new CodedInputStream(message.Payload.ToByteArray());
        while (!input.IsAtEnd)
        {
            uint tag = input.ReadTag();
            if (tag == 0)
                break;

            switch (tag >> 3)
            {
                case 1:
                    EnsureWireType(tag, WireFormat.WireType.Varint, 1);
                    input.SkipLastField();
                    break;
                case 2:
                    EnsureWireType(tag, WireFormat.WireType.Varint, 2);
                    if (accountId.HasValue)
                        throw new InvalidDataException("cTrader UnrealizedPnL odpověď obsahuje duplicitní AccountId.");
                    accountId = input.ReadInt64();
                    break;
                case 3:
                    EnsureWireType(tag, WireFormat.WireType.LengthDelimited, 3);
                    positions.Add(ParsePosition(input.ReadBytes()));
                    break;
                case 4:
                    EnsureWireType(tag, WireFormat.WireType.Varint, 4);
                    if (moneyDigits.HasValue)
                        throw new InvalidDataException("cTrader UnrealizedPnL odpověď obsahuje duplicitní MoneyDigits.");
                    moneyDigits = input.ReadUInt32();
                    break;
                default:
                    input.SkipLastField();
                    break;
            }
        }

        if (!accountId.HasValue)
            throw new InvalidDataException("cTrader UnrealizedPnL odpovědi chybí povinný AccountId.");
        if (!moneyDigits.HasValue)
            throw new InvalidDataException("cTrader UnrealizedPnL odpovědi chybí povinné MoneyDigits.");

        return new CTraderPositionUnrealizedPnlResponse(accountId.Value, moneyDigits.Value, positions);
    }

    private static CTraderPositionUnrealizedPnlValue ParsePosition(ByteString payload)
    {
        long? positionId = null;
        long? grossPnl = null;
        long? netPnl = null;
        using var input = new CodedInputStream(payload.ToByteArray());
        while (!input.IsAtEnd)
        {
            uint tag = input.ReadTag();
            if (tag == 0)
                break;

            switch (tag >> 3)
            {
                case 1:
                    EnsureWireType(tag, WireFormat.WireType.Varint, 1);
                    if (positionId.HasValue)
                        throw new InvalidDataException("cTrader UnrealizedPnL položka obsahuje duplicitní PositionId.");
                    positionId = input.ReadInt64();
                    break;
                case 2:
                    EnsureWireType(tag, WireFormat.WireType.Varint, 2);
                    if (grossPnl.HasValue)
                        throw new InvalidDataException("cTrader UnrealizedPnL položka obsahuje duplicitní GrossUnrealizedPnL.");
                    grossPnl = input.ReadInt64();
                    break;
                case 3:
                    EnsureWireType(tag, WireFormat.WireType.Varint, 3);
                    if (netPnl.HasValue)
                        throw new InvalidDataException("cTrader UnrealizedPnL položka obsahuje duplicitní NetUnrealizedPnL.");
                    netPnl = input.ReadInt64();
                    break;
                default:
                    input.SkipLastField();
                    break;
            }
        }

        if (!positionId.HasValue || !grossPnl.HasValue || !netPnl.HasValue)
            throw new InvalidDataException("cTrader UnrealizedPnL položce chybí PositionId, GrossUnrealizedPnL nebo NetUnrealizedPnL.");

        return new CTraderPositionUnrealizedPnlValue(positionId.Value, grossPnl.Value, netPnl.Value);
    }

    private static void EnsureWireType(uint tag, WireFormat.WireType expected, int fieldNumber)
    {
        if ((WireFormat.WireType)(tag & 7) != expected)
            throw new InvalidDataException($"cTrader UnrealizedPnL pole {fieldNumber} má neočekávaný protobuf wire type.");
    }
}
