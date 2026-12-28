using GalileoTrading.Models;
using GalileoTrading.Services;

namespace GalileoTrading;

public sealed class CandleChartPanel : Panel
{
    private IReadOnlyList<CandleRow> _candles = [];
    private readonly List<ChartSample> _samples = [];
    private readonly List<TradeMarker> _entryMarkers = [];
    private readonly List<TradeMarker> _exitMarkers = [];
    private readonly HScrollBar _horizontalScrollBar = new() { Dock = DockStyle.Bottom, Height = 18 };
    private int _windowStart;
    private int _windowCount;
    private int _stride = 1;
    private bool _updatingScrollBar;
    private bool _followLatest = true;
    private Point _mousePosition;
    private bool _mouseInside;
    private bool _isMeasuring;
    private Point _measurementStart;
    private Point _measurementEnd;
    private decimal _measurementMarginEur;
    private ReversalStrategyParameters? _measurementParameters;

    public CandleChartPanel()
    {
        DoubleBuffered = true;
        BackColor = Color.White;
        BorderStyle = BorderStyle.FixedSingle;
        _mousePosition = Point.Empty;
        _horizontalScrollBar.ValueChanged += (_, _) =>
        {
            if (_updatingScrollBar) return;
            _windowStart = _horizontalScrollBar.Value;
            _followLatest = _windowStart + _windowCount >= _candles.Count;
            RefreshSamples();
            Invalidate();
        };
        Controls.Add(_horizontalScrollBar);
        Resize += (_, _) =>
        {
            if (_candles.Count == 0) return;
            RefreshSamples();
            Invalidate();
        };
        MouseWheel += OnMouseWheel;
        MouseMove += OnMouseMove;
        MouseDown += OnMouseDown;
        MouseUp += OnMouseUp;
        MouseLeave += (_, _) => { _mouseInside = false; Invalidate(); };
    }

    public void SetMeasurementContext(ReversalStrategyParameters parameters, decimal marginEur)
    {
        _measurementParameters = parameters;
        _measurementMarginEur = marginEur;
    }

    public void SetData(IReadOnlyList<CandleRow> candles, IReadOnlyList<BacktestTrade> trades)
    {
        _selectedTrade = null;
        _candles = candles;
        _entryMarkers.Clear();
        _exitMarkers.Clear();
        foreach (var trade in trades)
        {
            int entryIndex = FindCandleIndex(trade.EntryTimeUtc, 0);
            int exitIndex = FindCandleIndex(trade.ExitTimeUtc, 0);
            if (entryIndex >= 0) _entryMarkers.Add(new TradeMarker(entryIndex, trade.ProfitEur));
            if (exitIndex >= 0) _exitMarkers.Add(new TradeMarker(exitIndex, trade.ProfitEur));
        }
        _entryMarkers.Sort((left, right) => left.Index.CompareTo(right.Index));
        _exitMarkers.Sort((left, right) => left.Index.CompareTo(right.Index));
        _windowStart = 0;
        _windowCount = candles.Count;
        _followLatest = true;
        UpdateScrollBar();
        RefreshSamples();
        Invalidate();
    }

    public void SetLiveData(IReadOnlyList<CandleRow> candles)
    {
        bool followLatest = _followLatest;
        _selectedTrade = null;
        _entryMarkers.Clear();
        _exitMarkers.Clear();
        _candles = candles;
        _windowCount = _windowCount <= 0 ? candles.Count : Math.Min(_windowCount, candles.Count);
        if (followLatest)
            _windowStart = Math.Max(0, candles.Count - _windowCount);
        _followLatest = followLatest;
        UpdateScrollBar();
        RefreshSamples();
        Invalidate();
    }

    public void HighlightTrade(BacktestTrade? trade)
    {
        _selectedTrade = trade;
        if (trade is not null) _measurementMarginEur = trade.MarginEur;
        CenterSelectedTradeIfOutside();
        UpdateScrollBar();
        RefreshSamples();
        Invalidate();
    }

    private BacktestTrade? _selectedTrade;

    private void OnMouseWheel(object? sender, MouseEventArgs e)
    {
        if (_candles.Count == 0) return;
        int oldCount = _windowCount == 0 ? _candles.Count : _windowCount;
        int newCount = e.Delta > 0
            ? Math.Max(20, oldCount * 4 / 5)
            : Math.Min(_candles.Count, oldCount * 5 / 4);
        if (newCount == oldCount) return;
        _windowCount = newCount;
        CenterSelectedTradeIfOutside();
        UpdateScrollBar();
        RefreshSamples();
        Invalidate();
    }

    private void OnMouseMove(object? sender, MouseEventArgs e)
    {
        _mousePosition = e.Location;
        _mouseInside = true;
        if (_isMeasuring) _measurementEnd = e.Location;
        Invalidate();
    }

    private void OnMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || _candles.Count == 0 || !GetPlotRectangle().Contains(e.Location))
            return;

        _isMeasuring = true;
        _measurementStart = e.Location;
        _measurementEnd = e.Location;
        Capture = true;
        Invalidate();
    }

    private void OnMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || !_isMeasuring) return;
        _isMeasuring = false;
        Capture = false;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (_candles.Count == 0)
        {
            TextRenderer.DrawText(e.Graphics, "Žádná historická data", Font, ClientRectangle, Color.DimGray,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        var plot = new Rectangle(68, 12, Math.Max(20, Width - 82), Math.Max(20, Height - 66));
        int visibleCount = Math.Min(_windowCount, _candles.Count - _windowStart);
        int startIndex = _windowStart;
        if (visibleCount <= 0 || _samples.Count == 0) return;

        decimal min = _samples.Min(sample => sample.Low);
        decimal max = _samples.Max(sample => sample.High);
        if (min == max) max = min + 1m;
        decimal range = max - min;

        using var gridPen = new Pen(Color.FromArgb(230, 230, 230));
        using var axisFont = new Font(Font.FontFamily, 8f);
        using var axisBrush = new SolidBrush(Color.DimGray);

        for (int i = 0; i <= 10; i++)
        {
            int y = plot.Top + plot.Height * i / 10;
            e.Graphics.DrawLine(gridPen, plot.Left, y, plot.Right, y);
            decimal value = max - range * i / 10m;
            e.Graphics.DrawString(value.ToString("0.####"), axisFont, axisBrush, 2, y - 8);
        }

        int sampledCount = _samples.Count;
        float step = (float)plot.Width / Math.Max(1, sampledCount);
        for (int i = 0; i <= 5; i++)
        {
            int sampledIndex = Math.Clamp((sampledCount - 1) * i / 5, 0, sampledCount - 1);
            float x = plot.Left + plot.Width * i / 5f;
            e.Graphics.DrawLine(gridPen, x, plot.Top, x, plot.Bottom);
            var candle = _candles[Math.Clamp(_samples[sampledIndex].Index, 0, _candles.Count - 1)];
            string label = candle.TimeUtc.ToLocalTime().ToString("dd.MM HH:mm");
            var labelSize = e.Graphics.MeasureString(label, axisFont);
            float labelX = Math.Clamp(x - labelSize.Width / 2f, plot.Left, Math.Max(plot.Left, plot.Right - labelSize.Width));
            e.Graphics.DrawString(label, axisFont, axisBrush, labelX, plot.Bottom + 4);
        }
        using var linePen = new Pen(Color.RoyalBlue, 1.5f);
        using var rangePen = new Pen(Color.FromArgb(90, Color.RoyalBlue));
        PointF? previous = null;
        for (int sampledIndex = 0; sampledIndex < sampledCount; sampledIndex++)
        {
            var sample = _samples[sampledIndex];
            float x = plot.Left + step * (sampledIndex + 0.5f);
            float closeY = plot.Bottom - (float)((sample.Close - min) / range * plot.Height);
            float highY = plot.Bottom - (float)((sample.High - min) / range * plot.Height);
            float lowY = plot.Bottom - (float)((sample.Low - min) / range * plot.Height);
            e.Graphics.DrawLine(rangePen, x, highY, x, lowY);
            var point = new PointF(x, closeY);
            if (previous.HasValue) e.Graphics.DrawLine(linePen, previous.Value, point);
            previous = point;
        }

        int endIndex = startIndex + visibleCount;
        DrawTradeMarkers(e.Graphics, _entryMarkers, startIndex, endIndex, plot, step, sampledCount, isEntry: true);
        DrawTradeMarkers(e.Graphics, _exitMarkers, startIndex, endIndex, plot, step, sampledCount, isEntry: false);

        if (_selectedTrade is not null)
        {
            var selectedColor = _selectedTrade.ProfitEur >= 0m ? Color.DarkGreen : Color.DarkRed;
            DrawSelectedVertical(e.Graphics, plot, step, startIndex, _stride, FindCandleIndex(_selectedTrade.EntryTimeUtc, 0), sampledCount, selectedColor);
            DrawSelectedVertical(e.Graphics, plot, step, startIndex, _stride, FindCandleIndex(_selectedTrade.ExitTimeUtc, 0), sampledCount, selectedColor);
            DrawEntryReference(e.Graphics, plot, step, startIndex, _stride, sampledCount,
                FindCandleIndex(_selectedTrade.EntryReferenceTimeUtc, 0), _selectedTrade.EntryReferencePrice, min, range,
                Color.DarkOrange);
            if (_selectedTrade.ReversalReferenceTimeUtc.HasValue && _selectedTrade.ReversalReferencePrice.HasValue)
                DrawEntryReference(e.Graphics, plot, step, startIndex, _stride, sampledCount,
                    FindCandleIndex(_selectedTrade.ReversalReferenceTimeUtc.Value, 0),
                    _selectedTrade.ReversalReferencePrice.GetValueOrDefault(), min, range, Color.MediumPurple);
            if (_selectedTrade.ExitReason == "Trailing SL" && _selectedTrade.TrailingPeakTimeUtc.HasValue &&
                _selectedTrade.TrailingPeakPrice.HasValue)
                DrawEntryReference(e.Graphics, plot, step, startIndex, _stride, sampledCount,
                    FindCandleIndex(_selectedTrade.TrailingPeakTimeUtc.Value, 0),
                    _selectedTrade.TrailingPeakPrice.Value, min, range, Color.DodgerBlue,
                    $"MAX {_selectedTrade.TrailingPeakPrice.Value:0.####}");
        }

        if (!_mouseInside) return;
        int hoverIndex = Math.Clamp((int)((_mousePosition.X - plot.Left) / step), 0, sampledCount - 1);
        float hoverX = plot.Left + step * (hoverIndex + 0.5f);
        using var hoverPen = new Pen(Color.Gray) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
        e.Graphics.DrawLine(hoverPen, hoverX, plot.Top, hoverX, plot.Bottom);

        int hoverDataIndex = Math.Min(_candles.Count - 1, _samples[hoverIndex].Index);
        var hover = _candles[hoverDataIndex];
        string text;
        if (_isMeasuring)
        {
            Point start = ClampToPlot(_measurementStart, plot);
            Point end = ClampToPlot(_measurementEnd, plot);
            using var measurePen = new Pen(Color.DarkOrange, 2f) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
            e.Graphics.DrawLine(measurePen, start, end);
            e.Graphics.FillEllipse(Brushes.DarkOrange, start.X - 4, start.Y - 4, 8, 8);
            e.Graphics.FillEllipse(Brushes.DarkOrange, end.X - 4, end.Y - 4, 8, 8);

            decimal startPrice = PriceAtY(start.Y, plot, min, range);
            decimal endPrice = PriceAtY(end.Y, plot, min, range);
            int startSample = Math.Clamp((int)((start.X - plot.Left) / step), 0, sampledCount - 1);
            var startCandle = _candles[Math.Min(_candles.Count - 1, _samples[startSample].Index)];
            int endSample = Math.Clamp((int)((end.X - plot.Left) / step), 0, sampledCount - 1);
            var endCandle = _candles[Math.Min(_candles.Count - 1, _samples[endSample].Index)];
            TimeSpan elapsed = endCandle.TimeUtc - startCandle.TimeUtc;
            decimal? buyEstimate = EstimateProfit("BUY", startPrice, endPrice);
            decimal? sellEstimate = EstimateProfit("SELL", startPrice, endPrice);
            text = $"{startCandle.TimeUtc.ToLocalTime():dd.MM HH:mm} → {endCandle.TimeUtc.ToLocalTime():dd.MM HH:mm}\n" +
                   $"Časový rozdíl: {FormatElapsed(elapsed)}\n" +
                   $"Cena: {startPrice:N2} → {endPrice:N2} ({endPrice - startPrice:+0.00;-0.00;0.00})\n" +
                   $"Pohyb BUY: {FormatEstimate(buyEstimate)} EUR | SELL: {FormatEstimate(sellEstimate)} EUR";
        }
        else
        {
            text = $"{hover.TimeUtc.ToLocalTime():dd.MM.yyyy HH:mm}\nClose: {hover.Close:0.####}\nH: {hover.High:0.####} L: {hover.Low:0.####}";
        }

        var size = e.Graphics.MeasureString(text, Font).ToSize();
        int tooltipX = Math.Min(Width - size.Width - 8, Math.Max(4, _mousePosition.X + 12));
        int tooltipY = Math.Min(Height - size.Height - 8, Math.Max(4, _mousePosition.Y - size.Height - 8));
        using var tooltipBrush = new SolidBrush(Color.FromArgb(235, 255, 255, 224));
        e.Graphics.FillRectangle(tooltipBrush, tooltipX, tooltipY, size.Width + 8, size.Height + 6);
        e.Graphics.DrawRectangle(Pens.DimGray, tooltipX, tooltipY, size.Width + 8, size.Height + 6);
        e.Graphics.DrawString(text, Font, Brushes.Black, tooltipX + 4, tooltipY + 3);
    }

    private Rectangle GetPlotRectangle() => new(68, 12, Math.Max(20, Width - 82), Math.Max(20, Height - 66));

    private static Point ClampToPlot(Point point, Rectangle plot) => new(
        Math.Clamp(point.X, plot.Left, plot.Right),
        Math.Clamp(point.Y, plot.Top, plot.Bottom));

    private static decimal PriceAtY(int y, Rectangle plot, decimal min, decimal range) =>
        min + range * (plot.Bottom - y) / plot.Height;

    private decimal? EstimateProfit(string side, decimal startPrice, decimal endPrice)
    {
        if (_measurementParameters is null || startPrice <= 0m || endPrice <= 0m)
            return null;

        decimal halfSpread = _measurementParameters.SpreadPrice / 2m;
        decimal entryExecution = side == "BUY" ? startPrice + halfSpread : startPrice - halfSpread;
        decimal exitExecution = side == "BUY" ? endPrice - halfSpread : endPrice + halfSpread;
        if (entryExecution <= 0m || exitExecution <= 0m)
            return null;
        return TradeEconomicsCalculator.CalculatePriceProfit(
            side, _measurementMarginEur, _measurementParameters.EffectiveLeverage, startPrice, entryExecution, exitExecution);
    }

    private static string FormatEstimate(decimal? estimate) => estimate.HasValue ? estimate.Value.ToString("+N2;-N2;0.00") : "—";

    private static string FormatElapsed(TimeSpan elapsed)
    {
        string sign = elapsed < TimeSpan.Zero ? "-" : "+";
        TimeSpan absolute = elapsed.Duration();
        return absolute.TotalDays >= 1
            ? $"{sign}{(int)absolute.TotalDays}d {absolute.Hours:00}:{absolute.Minutes:00}"
            : $"{sign}{(int)absolute.TotalHours:00}:{absolute.Minutes:00}";
    }

    private int FindCandleIndex(DateTime timeUtc, int startIndex)
    {
        int low = startIndex;
        int high = _candles.Count - 1;
        while (low <= high)
        {
            int middle = low + (high - low) / 2;
            if (_candles[middle].TimeUtc < timeUtc) low = middle + 1;
            else high = middle - 1;
        }
        return low < _candles.Count ? low : -1;
    }

    private void DrawTradeMarkers(Graphics graphics, List<TradeMarker> markers, int startIndex, int endIndex, Rectangle plot, float step, int sampledCount, bool isEntry)
    {
        int markerIndex = LowerBound(markers, startIndex);
        while (markerIndex < markers.Count && markers[markerIndex].Index < endIndex)
        {
            var marker = markers[markerIndex++];
            int sampled = Math.Clamp((marker.Index - startIndex) / _stride, 0, sampledCount - 1);
            float x = plot.Left + step * (sampled + 0.5f);
            Brush brush = marker.ProfitEur >= 0m ? Brushes.Green : Brushes.Red;
            float y = isEntry ? plot.Top - 1 : plot.Bottom - 7;
            graphics.FillEllipse(brush, x - 4, y, 8, 8);
        }
    }

    private static int LowerBound(List<TradeMarker> markers, int index)
    {
        int low = 0;
        int high = markers.Count;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            if (markers[middle].Index < index) low = middle + 1;
            else high = middle;
        }
        return low;
    }

    private void RefreshSamples()
    {
        _samples.Clear();
        int visibleCount = Math.Min(_windowCount, _candles.Count - _windowStart);
        if (visibleCount <= 0) return;
        int maxPoints = Math.Clamp(Math.Max(20, Width - 64), 20, 1920);
        _stride = Math.Max(1, (int)Math.Ceiling(visibleCount / (double)maxPoints));
        int end = _windowStart + visibleCount;
        for (int start = _windowStart; start < end; start += _stride)
        {
            int bucketEnd = Math.Min(end, start + _stride);
            decimal low = decimal.MaxValue;
            decimal high = decimal.MinValue;
            for (int index = start; index < bucketEnd; index++)
            {
                low = Math.Min(low, _candles[index].Low);
                high = Math.Max(high, _candles[index].High);
            }
            int lastIndex = bucketEnd - 1;
            _samples.Add(new ChartSample(lastIndex, low, high, _candles[lastIndex].Close));
        }
    }

    private void UpdateScrollBar()
    {
        _updatingScrollBar = true;
        try
        {
            _horizontalScrollBar.Minimum = 0;
            _horizontalScrollBar.Maximum = Math.Max(0, _candles.Count - 1);
            _horizontalScrollBar.LargeChange = Math.Max(1, Math.Min(_windowCount, Math.Max(1, _candles.Count)));
            _horizontalScrollBar.SmallChange = Math.Max(1, _windowCount / 20);
            int maxStart = Math.Max(0, _candles.Count - _windowCount);
            _windowStart = Math.Clamp(_windowStart, 0, maxStart);
            _horizontalScrollBar.Value = _windowStart;
        }
        finally
        {
            _updatingScrollBar = false;
        }
    }

    private void CenterSelectedTradeIfOutside()
    {
        if (_selectedTrade is null || _candles.Count == 0) return;
        int entryIndex = FindCandleIndex(_selectedTrade.EntryTimeUtc, 0);
        int exitIndex = FindCandleIndex(_selectedTrade.ExitTimeUtc, 0);
        int referenceIndex = FindCandleIndex(_selectedTrade.EntryReferenceTimeUtc, 0);
        int reversalReferenceIndex = _selectedTrade.ReversalReferenceTimeUtc.HasValue
            ? FindCandleIndex(_selectedTrade.ReversalReferenceTimeUtc.Value, 0) : -1;
        if (entryIndex < 0 || exitIndex < 0 || referenceIndex < 0) return;
        int visibleEnd = _windowStart + _windowCount;
        int requiredStart = Math.Min(entryIndex, referenceIndex);
        int requiredEnd = Math.Max(entryIndex, exitIndex);
        if (reversalReferenceIndex >= 0)
        {
            requiredStart = Math.Min(requiredStart, reversalReferenceIndex);
            requiredEnd = Math.Max(requiredEnd, reversalReferenceIndex);
        }
        if (_selectedTrade.TrailingPeakTimeUtc.HasValue)
        {
            int peakIndex = FindCandleIndex(_selectedTrade.TrailingPeakTimeUtc.Value, 0);
            if (peakIndex >= 0)
            {
                requiredStart = Math.Min(requiredStart, peakIndex);
                requiredEnd = Math.Max(requiredEnd, peakIndex);
            }
        }
        if (requiredStart >= _windowStart && requiredEnd < visibleEnd) return;

        int tradeLength = requiredEnd - requiredStart + 1;
        int desiredStart = tradeLength > _windowCount
            ? requiredStart
            : requiredStart + tradeLength / 2 - _windowCount / 2;
        _windowStart = Math.Clamp(desiredStart, 0, Math.Max(0, _candles.Count - _windowCount));
    }

    private static void DrawSelectedVertical(Graphics graphics, Rectangle plot, float step, int startIndex, int stride, int dataIndex, int sampledCount, Color color)
    {
        if (dataIndex < startIndex || dataIndex >= startIndex + sampledCount * stride) return;
        int sampled = Math.Clamp((dataIndex - startIndex) / stride, 0, sampledCount - 1);
        float x = plot.Left + step * (sampled + 0.5f);
        using var pen = new Pen(color, 2f);
        graphics.DrawLine(pen, x, plot.Top, x, plot.Bottom);
    }

    private static void DrawEntryReference(
        Graphics graphics, Rectangle plot, float step, int startIndex, int stride, int sampledCount,
        int dataIndex, decimal referencePrice, decimal min, decimal range, Color color, string? label = null)
    {
        if (dataIndex < startIndex || dataIndex >= startIndex + sampledCount * stride) return;
        int sampled = Math.Clamp((dataIndex - startIndex) / stride, 0, sampledCount - 1);
        float x = plot.Left + step * (sampled + 0.5f);
        float y = plot.Bottom - (float)((referencePrice - min) / range * plot.Height);
        using var pen = new Pen(color, 2f) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
        using var brush = new SolidBrush(color);
        graphics.DrawLine(pen, x, plot.Top, x, plot.Bottom);
        graphics.FillEllipse(brush, x - 4f, y - 4f, 8f, 8f);
        if (label is not null)
            graphics.DrawString(label, SystemFonts.MessageBoxFont, brush, Math.Min(plot.Right - 80f, x + 5f), Math.Max(plot.Top, y - 18f));
    }

    private readonly record struct ChartSample(int Index, decimal Low, decimal High, decimal Close);
    private readonly record struct TradeMarker(int Index, decimal ProfitEur);
}
