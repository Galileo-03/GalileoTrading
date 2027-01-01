using System.Text;
using GalileoTrading.Models;
using Google.Protobuf;
using OpenAPI.Net;

namespace GalileoTrading.Services;

public sealed record CommissionRateInterpretation(decimal Value, string Unit);

public static class CTraderFinancialMetadataMapper
{
    public static IReadOnlyList<DynamicLeverageTierSnapshot> MapLeverageTiers(
        IEnumerable<ProtoOADynamicLeverageTier> tiers)
    {
        ArgumentNullException.ThrowIfNull(tiers);
        return tiers.Select(tier => new DynamicLeverageTierSnapshot(tier.Volume, tier.Leverage)).ToArray();
    }

    public static InstrumentFinancialMetadata MapSymbol(ProtoOASymbol symbol, DateTime? capturedAtUtc = null)
    {
        ArgumentNullException.ThrowIfNull(symbol);

        CommissionRateInterpretation? commissionRate = symbol.HasPreciseTradingCommissionRate && symbol.HasCommissionType &&
            (int)symbol.CommissionType is >= 1 and <= 4
            ? DecodeTradingCommissionRate((int)symbol.CommissionType, symbol.PreciseTradingCommissionRate)
            : null;
        decimal? pnlConversionFeeFraction = symbol.HasPnlConversionFeeRate
            ? DecodePnlConversionFeeFraction(symbol.PnlConversionFeeRate)
            : null;

        return new InstrumentFinancialMetadata
        {
            TradingCalendar = new TradingCalendarSnapshot
            {
                SymbolId = symbol.SymbolId,
                CapturedAtUtc = (capturedAtUtc ?? DateTime.UtcNow).ToUniversalTime(),
                Source = "cTrader ProtoOASymbol schedule/holiday snapshot; historical effective dates are not provided.",
                Periods =
                [
                    new TradingCalendarPeriodSnapshot
                    {
                        ScheduleTimeZone = symbol.HasScheduleTimeZone ? symbol.ScheduleTimeZone : null,
                        WeeklyIntervals = symbol.Schedule.Select(interval =>
                            new TradingSessionIntervalSnapshot(interval.StartSecond, interval.EndSecond)).ToArray(),
                        Holidays = symbol.Holiday.Select(holiday => new TradingHolidaySnapshot(
                            holiday.HasHolidayDate ? holiday.HolidayDate : null,
                            holiday.HasIsRecurring ? holiday.IsRecurring : null,
                            holiday.HasScheduleTimeZone ? holiday.ScheduleTimeZone : null,
                            holiday.HasStartSecond ? holiday.StartSecond : null,
                            holiday.HasEndSecond ? holiday.EndSecond : null,
                            holiday.HasName ? holiday.Name : "")).ToArray()
                    }
                ]
            },
            MeasurementUnits = ReadMeasurementUnits(symbol),
            MeasurementUnitsSource = "ProtoOASymbol protobuf field 40 (measurementUnits); extracted from unknown fields because cTrader.OpenAPI.Net 1.4.4 does not generate this property.",
            RawLotSizeProtocol = symbol.HasLotSize ? symbol.LotSize : null,
            ContractSizePerLotDerived = symbol.HasLotSize && symbol.LotSize > 0
                ? TradeEconomicsCalculator.GetContractSizePerLot(symbol.LotSize)
                : null,
            RawMinVolumeProtocol = symbol.HasMinVolume ? symbol.MinVolume : null,
            RawMaxVolumeProtocol = symbol.HasMaxVolume ? symbol.MaxVolume : null,
            RawStepVolumeProtocol = symbol.HasStepVolume ? symbol.StepVolume : null,
            Digits = symbol.Digits,
            PipPosition = symbol.HasPipPosition ? symbol.PipPosition : null,
            SwapLong = symbol.HasSwapLong ? (decimal)symbol.SwapLong : null,
            SwapShort = symbol.HasSwapShort ? (decimal)symbol.SwapShort : null,
            SwapCalculationTypeValue = symbol.HasSwapCalculationType ? (int)symbol.SwapCalculationType : null,
            SwapCalculationType = symbol.HasSwapCalculationType ? symbol.SwapCalculationType.ToString() : null,
            SwapRollover3Days = symbol.HasSwapRollover3Days ? (int)symbol.SwapRollover3Days : null,
            SwapPeriodHours = symbol.HasSwapPeriod ? symbol.SwapPeriod : null,
            SwapTimeMinutesUtc = symbol.HasSwapTime ? symbol.SwapTime : null,
            SkipSwapPeriods = symbol.HasSkipSWAPPeriods ? symbol.SkipSWAPPeriods : null,
            ChargeSwapAtWeekends = symbol.HasChargeSwapAtWeekends ? symbol.ChargeSwapAtWeekends : null,
            RolloverCommissionRaw = symbol.HasRolloverCommission ? symbol.RolloverCommission : null,
            SkipRolloverDays = symbol.HasSkipRolloverDays ? symbol.SkipRolloverDays : null,
            RolloverCommission3Days = symbol.HasRolloverCommission3Days
                ? (int)symbol.RolloverCommission3Days : null,
            CommissionTypeValue = symbol.HasCommissionType ? (int)symbol.CommissionType : null,
            CommissionType = symbol.HasCommissionType ? symbol.CommissionType.ToString() : null,
            PreciseTradingCommissionRateRaw = symbol.HasPreciseTradingCommissionRate
                ? symbol.PreciseTradingCommissionRate : null,
            TradingCommissionRate = commissionRate?.Value,
            TradingCommissionRateUnit = commissionRate?.Unit,
            MinCommissionTypeValue = symbol.HasMinCommissionType ? (int)symbol.MinCommissionType : null,
            MinCommissionType = symbol.HasMinCommissionType ? symbol.MinCommissionType.ToString() : null,
            MinCommissionAsset = symbol.HasMinCommissionAsset ? symbol.MinCommissionAsset : null,
            PreciseMinCommissionRaw = symbol.HasPreciseMinCommission ? symbol.PreciseMinCommission : null,
            PreciseMinCommissionAmount = symbol.HasPreciseMinCommission
                ? symbol.PreciseMinCommission / 100_000_000m : null,
            PnlConversionFeeRateRaw = symbol.HasPnlConversionFeeRate ? symbol.PnlConversionFeeRate : null,
            PnlConversionFeePercent = pnlConversionFeeFraction * 100m,
            PnlConversionFeeFraction = pnlConversionFeeFraction,
            LeverageId = symbol.HasLeverageId ? symbol.LeverageId : null
        };
    }

    public static CommissionRateInterpretation DecodeTradingCommissionRate(int commissionType, long preciseRate)
    {
        if (preciseRate < 0)
            throw new ArgumentOutOfRangeException(nameof(preciseRate));
        return commissionType switch
        {
            1 => new CommissionRateInterpretation(preciseRate / 100_000_000m, "USD per 1,000,000 USD traded"),
            2 => new CommissionRateInterpretation(preciseRate / 100_000_000m, "USD per lot"),
            3 => new CommissionRateInterpretation(preciseRate / 100_000m, "percent of traded value"),
            4 => new CommissionRateInterpretation(preciseRate / 100_000_000m, "quote currency per lot"),
            _ => throw new ArgumentOutOfRangeException(nameof(commissionType), commissionType,
                "Unsupported cTrader commission type; the precise rate cannot be interpreted safely.")
        };
    }

    public static decimal DecodePnlConversionFeeFraction(int rawRate)
    {
        if (rawRate < 0)
            throw new ArgumentOutOfRangeException(nameof(rawRate));
        return rawRate / 10_000m;
    }

    private static string? ReadMeasurementUnits(ProtoOASymbol symbol)
    {
        byte[] bytes = MessageExtensions.ToByteArray(symbol);
        int offset = 0;
        string? value = null;
        while (offset < bytes.Length)
        {
            ulong tag = ReadVarint(bytes, ref offset);
            int fieldNumber = checked((int)(tag >> 3));
            int wireType = (int)(tag & 7);
            if (fieldNumber == 40 && wireType == 2)
            {
                int length = checked((int)ReadVarint(bytes, ref offset));
                if (length < 0 || offset > bytes.Length - length)
                    throw new InvalidDataException("Invalid protobuf length for cTrader measurementUnits field.");
                value = Encoding.UTF8.GetString(bytes, offset, length);
                offset += length;
                continue;
            }

            SkipField(bytes, ref offset, wireType);
        }
        return value;
    }

    private static ulong ReadVarint(byte[] bytes, ref int offset)
    {
        ulong value = 0;
        for (int shift = 0; shift < 64; shift += 7)
        {
            if (offset >= bytes.Length)
                throw new InvalidDataException("Truncated protobuf varint in cTrader symbol metadata.");
            byte current = bytes[offset++];
            value |= (ulong)(current & 0x7f) << shift;
            if ((current & 0x80) == 0)
                return value;
        }
        throw new InvalidDataException("Invalid protobuf varint in cTrader symbol metadata.");
    }

    private static void SkipField(byte[] bytes, ref int offset, int wireType)
    {
        switch (wireType)
        {
            case 0:
                _ = ReadVarint(bytes, ref offset);
                break;
            case 1:
                offset = checked(offset + 8);
                break;
            case 2:
                int length = checked((int)ReadVarint(bytes, ref offset));
                offset = checked(offset + length);
                break;
            case 5:
                offset = checked(offset + 4);
                break;
            default:
                throw new InvalidDataException($"Unsupported protobuf wire type {wireType} in cTrader symbol metadata.");
        }
        if (offset > bytes.Length)
            throw new InvalidDataException("Truncated protobuf field in cTrader symbol metadata.");
    }
}
