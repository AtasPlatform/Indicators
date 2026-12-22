namespace ATAS.Indicators.Technical
{
	using System;
	using System.Collections.Generic;
	using System.ComponentModel;
	using System.ComponentModel.DataAnnotations;
	using System.Runtime.Serialization;

	using ATAS.Indicators.Drawing;

	using OFT.Attributes;
	using OFT.Attributes.Editors;
    using OFT.Localization;
    using Utils.Common.Logging;

	using Color = System.Drawing.Color;
    
    [DisplayName("Pivots")]
    [Display(ResourceType = typeof(Strings), Description = nameof(Strings.PivotsDescription))]
    [HelpLink("https://help.atas.net/support/solutions/articles/72000602446")]
    public class Pivots : Indicator, ISessionTimeAnchorIndicator
    {
        #region Nested types

        public enum Period
        { 
	        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.M1))]
            M1 = 1,

            [Display(ResourceType = typeof(Strings), Name = nameof(Strings.M5))]
            M5 = 3,

            [Display(ResourceType = typeof(Strings), Name = nameof(Strings.M10))]
            M10 = 4,

            [Display(ResourceType = typeof(Strings), Name = nameof(Strings.M15))]
            M15 = 5,

            [Display(ResourceType = typeof(Strings), Name = nameof(Strings.M30))]
            M30 = 6,

            [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Hourly))]
            Hourly = -1,

            [Display(ResourceType = typeof(Strings), Name = nameof(Strings.H4))]
            H4 = 7,

            [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Daily))]
            Daily = 0,

            [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Weekly))]
            Weekly = 10,

            [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Monthly))]
            Monthly = 20
        }

        public enum TextLocation
        {
            [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Left))]
            Left = 0,

            [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Right))]
            Right = 1
        }

        public enum Formula
        {
            [Display(Name = "PP +/- 2(High - Low)")]
            HighLow,
            [Display(Name = "High/Low + 2(PP - Low/High)")]
            PpHighLow
        }

        #endregion

        #region Const fields

        // The first-bar period check walks back across the non-trading gap before bar 0
        // (maintenance break, weekend, holidays) to find the previous trading moment;
        // longer stretches are treated as unknown and the first period stays hidden.
        private const int _maxNonTradingGapDays = 10;

        #endregion

        #region Static fields

        // Coarse step for scanning the non-trading gap; must be shorter than any real
        // trading-session working block so a block cannot be stepped over.
        private static readonly TimeSpan _gapProbeStep = TimeSpan.FromMinutes(30);

        #endregion

        #region Fields

        private readonly ValueDataSeries _m1Series = new("M1Series", "M1")
        {
            Color = DefaultColors.Blue.Convert(),
            ScaleIt = false,
            VisualType = VisualMode.Hash,
            DescriptionKey = nameof(Strings.MidLineSettingsDescription)
        };
        private readonly ValueDataSeries _m2Series = new("M2Series", "M2")
        {
            Color = DefaultColors.Blue.Convert(),
            ScaleIt = false,
            VisualType = VisualMode.Hash,
            DescriptionKey = nameof(Strings.MidLineSettingsDescription)
        };
        private readonly ValueDataSeries _m3Series = new("M3Series", "M3")
        {
            Color = DefaultColors.Blue.Convert(),
            ScaleIt = false,
            VisualType = VisualMode.Hash,
            DescriptionKey = nameof(Strings.MidLineSettingsDescription)
        };
        private readonly ValueDataSeries _m4Series = new("M4Series", "M4")
        {
            Color = DefaultColors.Blue.Convert(),
            ScaleIt = false,
            VisualType = VisualMode.Hash,
            DescriptionKey = nameof(Strings.MidLineSettingsDescription)
        };

        private readonly ValueDataSeries _ppSeries = new("PpSeries", "PP")
        {
            ScaleIt = false,
            Color = Color.Goldenrod.Convert(),
            VisualType = VisualMode.Hash,
            DescriptionKey = nameof(Strings.BaseLineSettingsDescription)
        };
        private readonly ValueDataSeries _r1Series = new("R1Series", "R1")
        {
            Color = DefaultColors.Aqua.Convert(),
            ScaleIt = false,
            VisualType = VisualMode.Hash,
            DescriptionKey = nameof(Strings.ResistanceLineSettingsDescription)
        };
        private readonly ValueDataSeries _r2Series = new("R2Series", "R2")
        {
            Color = DefaultColors.Aqua.Convert(),
            ScaleIt = false,
            VisualType = VisualMode.Hash,
            DescriptionKey = nameof(Strings.ResistanceLineSettingsDescription)
        };
        private readonly ValueDataSeries _r3Series = new("R3Series", "R3")
        {
            Color = DefaultColors.Aqua.Convert(),
            ScaleIt = false,
            VisualType = VisualMode.Hash,
            DescriptionKey = nameof(Strings.ResistanceLineSettingsDescription)
        };
        private readonly ValueDataSeries _s1Series = new("S1Series", "S1")
        {
            ScaleIt = false,
            Color = Color.Crimson.Convert(),
            VisualType = VisualMode.Hash,
            DescriptionKey = nameof(Strings.SupportLineSettingsDescription)
        };
        private readonly ValueDataSeries _s2Series = new("S2Series", "S2")
        {
            ScaleIt = false,
            Color = Color.Crimson.Convert(),
            VisualType = VisualMode.Hash,
            DescriptionKey = nameof(Strings.SupportLineSettingsDescription)
        };
        private readonly ValueDataSeries _s3Series = new("S3Series", "S3")
        {
            ScaleIt = false,
            Color = Color.Crimson.Convert(),
            VisualType = VisualMode.Hash,
            DescriptionKey = nameof(Strings.SupportLineSettingsDescription)
        };

        private readonly Queue<int> _sessionStarts;

        private decimal _prevDayClose;
        private decimal _prevDayHigh;
        private decimal _prevDayLow;

        private int _fontSize = 12;
        private int _id;
        private int _lastBar;

        private int _lastNewSessionBar = -1;

        private decimal _m1;
        private decimal _m2;
        private decimal _m3;
        private decimal _m4;
        private bool _newSessionWasStarted;
        private bool _firstBarStartsPeriod;
        private Period _pivotRange;

        private decimal _pp;
        private decimal _r1;
        private decimal _r2;
        private decimal _r3;

        private decimal _s1;
        private decimal _s2;
        private decimal _s3;
        private TimeSpan _sessionBegin = new(0, 0, 0);
        private TimeSpan _sessionEnd = new(23, 59, 59);

        private bool _showText = true;

        private TextLocation _textLocation;
        private bool _useCustomSession;
        // PLAT-907: a new indicator anchors its session to the exchange time (product, 17.12.2026); OnDeserializing keeps the chart time of settings saved without the anchor.
        private SessionTimeAnchors _timeAnchor = SessionTimeAnchors.ExchangeTime;
        private Formula _formula = Formula.HighLow;

        #endregion

        #region Properties

        #region Settings

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.ThirdFormula), GroupName = nameof(Strings.Settings), Description = nameof(Strings.CalculationModeDescription), Order = 5)]
        public Formula ThirdFormula
        {
            get => _formula;
            set
            {
                _formula = value;
                RecalculateValues();
            }
        }

        [Range(1, int.MaxValue)]
        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.RenderPeriods), GroupName = nameof(Strings.Settings), Description = nameof(Strings.PeriodsCountFilterDescription), Order = 10)]
        public FilterInt RenderPeriodsFilter { get; set; } = new(true)
        { Value = 3, Enabled = false };

        [Parameter]
        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.PivotRange), GroupName = nameof(Strings.Settings), Description = nameof(Strings.PeriodTypeDescription), Order = 15)]
        public Period PivotRange
        {
            get => _pivotRange;
            set
            {
                _pivotRange = value;
                RecalculateValues();
            }
        }

        #endregion

        #region CustomSession

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Enabled), GroupName = nameof(Strings.CustomSession), Description = nameof(Strings.IsCustomSessionDescription), Order = 20)]
        public bool UseCustomSession
        {
            get => _useCustomSession;
            set
            {
                _useCustomSession = value;
                RecalculateValues();
                RaisePropertyChanged(nameof(UseCustomSession));
            }
        }

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.SessionBegin), GroupName = nameof(Strings.CustomSession), Description = nameof(Strings.SessionBeginDescription), Order = 30)]
        [Mask(MaskTypes.DateTimeAdvancingCaret, "HH:mm:ss")]
        [EnabledWhen(nameof(UseCustomSession), true)]
        public TimeSpan SessionBegin
        {
            get => _sessionBegin;
            set
            {
                _sessionBegin = value;
                RecalculateValues();
            }
        }

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.SessionEnd), GroupName = nameof(Strings.CustomSession), Description = nameof(Strings.SessionEndDescription), Order = 40)]
        [Mask(MaskTypes.DateTimeAdvancingCaret, "HH:mm:ss")]
        [EnabledWhen(nameof(UseCustomSession), true)]
        public TimeSpan SessionEnd
        {
            get => _sessionEnd;
            set
            {
                _sessionEnd = value;
                RecalculateValues();
            }
        }

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.SessionTimeAnchor), GroupName = nameof(Strings.CustomSession), Description = nameof(Strings.SessionTimeAnchorDescription), Order = 45)]
        [EnabledWhen(nameof(UseCustomSession), true)]
        public SessionTimeAnchors TimeAnchor
        {
            get => _timeAnchor;
            set
            {
                _timeAnchor = value;

                if (_useCustomSession)
                    RecalculateValues();
            }
        }

        SessionTimeAnchors? ISessionTimeAnchorIndicator.TimeAnchor => UseCustomSession ? TimeAnchor : null;

        #endregion

        #region Text

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Show), GroupName = nameof(Strings.Text), Description = nameof(Strings.IsNeedShowLabelDescription), Order = 50)]
        public bool ShowText
        {
            get => _showText;
            set
            {
                _showText = value;
                RecalculateValues();
            }
        }

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.TextSize), GroupName = nameof(Strings.Text), Description = nameof(Strings.FontSizeDescription), Order = 60)]
        [Range(1, 1000)]
        public int FontSize
        {
            get => _fontSize;
            set
            {
                _fontSize = Math.Max(9, value);
                RecalculateValues();
            }
        }

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.TextLocation), GroupName = nameof(Strings.Text), Description = nameof(Strings.LabelLocationDescription), Order = 70)]
        public TextLocation Location
        {
            get => _textLocation;
            set
            {
                _textLocation = value;
                RecalculateValues();
            }
        }

        #endregion

        #endregion

        #region ctor

        public Pivots()
            : base(true)
        {
            _sessionStarts = new Queue<int>();
            DenyToChangePanel = true;

            DataSeries[0] = _ppSeries;

            DataSeries.Add(_s1Series);
            DataSeries.Add(_s2Series);
            DataSeries.Add(_s3Series);

            DataSeries.Add(_r1Series);
            DataSeries.Add(_r2Series);
            DataSeries.Add(_r3Series);

            DataSeries.Add(_m1Series);
            DataSeries.Add(_m2Series);
            DataSeries.Add(_m3Series);
            DataSeries.Add(_m4Series);

            _ppSeries.PropertyChanged += SeriesPropertyChanged;
            _s1Series.PropertyChanged += SeriesPropertyChanged;
            _s2Series.PropertyChanged += SeriesPropertyChanged;
            _s3Series.PropertyChanged += SeriesPropertyChanged;

            _r1Series.PropertyChanged += SeriesPropertyChanged;
            _r2Series.PropertyChanged += SeriesPropertyChanged;
            _r3Series.PropertyChanged += SeriesPropertyChanged;

            _m1Series.PropertyChanged += SeriesPropertyChanged;
            _m2Series.PropertyChanged += SeriesPropertyChanged;
            _m3Series.PropertyChanged += SeriesPropertyChanged;
            _m4Series.PropertyChanged += SeriesPropertyChanged;
        }

        #endregion

        #region Protected methods

        protected override void OnCalculate(int bar, decimal value)
        {
            if (bar == 0)
            {
                _lastNewSessionBar = -1;
                _lastBar = 0;
                _sessionStarts.Clear();
                _newSessionWasStarted = false;
                _firstBarStartsPeriod = IsFirstBarPeriodStart();
                DataSeries.ForEach(x => x.Clear());
                Labels.Clear();
                _prevDayHigh = _prevDayLow = _prevDayClose = 0;
            }

            if (RenderPeriodsFilter.Enabled && RenderPeriodsFilter.Value <= 0)
                return;

            _ppSeries[bar] = 0;
            _s1Series[bar] = 0;
            _s2Series[bar] = 0;
            _s3Series[bar] = 0;
            _r1Series[bar] = 0;
            _r2Series[bar] = 0;
            _r3Series[bar] = 0;

            var candle = GetCandle(bar);
            var inSession = !UseCustomSession || InsideSession(bar);
            var isNewSession = IsNeSession(bar);

            if (isNewSession && inSession && _lastNewSessionBar != bar)
            {
                // Pivots are calculated from the HLC of the previous period, so they can be
                // displayed only when that period is fully covered by the loaded history —
                // otherwise the line values would change as more history is loaded. The
                // session start at bar 0 is synthetic (history may begin mid-period), so the
                // first period is trusted as a calculation base only when bar 0 is known to
                // begin its period.
                var hasCompletePreviousPeriod = _lastNewSessionBar > 0
                    || _lastNewSessionBar == 0 && _firstBarStartsPeriod;

                if (hasCompletePreviousPeriod)
                {
                    _sessionStarts.Enqueue(bar);

                    if (RenderPeriodsFilter.Enabled)
                    {
                        while (_sessionStarts.Count > RenderPeriodsFilter.Value)
                        {
                            RemoveLabels(_sessionStarts.Peek());

                            for (var i = _sessionStarts.Dequeue(); i < _sessionStarts.Peek(); i++)
                            {
                                _ppSeries[i] = 0;
                                _s1Series[i] = 0;
                                _s2Series[i] = 0;
                                _s3Series[i] = 0;

                                _r1Series[i] = 0;
                                _r2Series[i] = 0;
                                _r3Series[i] = 0;

                                _m1Series[i] = 0;
                                _m2Series[i] = 0;
                                _m3Series[i] = 0;
                                _m4Series[i] = 0;
                            }
                        }
                    }

                    _newSessionWasStarted = true;

                    var close = _prevDayClose == 0 ? candle.Close : _prevDayClose;

                    _pp = (_prevDayHigh + _prevDayLow + close) / 3;
                    _s1 = 2 * _pp - _prevDayHigh;
                    _r1 = 2 * _pp - _prevDayLow;
                    _s2 = _pp - (_prevDayHigh - _prevDayLow);
                    _r2 = _pp + (_prevDayHigh - _prevDayLow);

                    _s3 = ThirdFormula is Formula.HighLow
                        ? _pp - 2 * (_prevDayHigh - _prevDayLow)
                        : _prevDayLow - 2 * (_prevDayHigh - _pp);

                    _r3 = ThirdFormula is Formula.HighLow
                        ? _pp + 2 * (_prevDayHigh - _prevDayLow)
                        : _prevDayHigh + 2 * (_pp - _prevDayLow);

                    _m1 = (_s1 + _s2) / 2;
                    _m2 = (_s1 + _pp) / 2;
                    _m3 = (_r1 + _pp) / 2;
                    _m4 = (_r1 + _r2) / 2;
                }

                _lastNewSessionBar = bar;
                _id = bar;

                _prevDayHigh = candle.High;
                _prevDayLow = candle.Low;
                _prevDayClose = candle.Close;
            }
            else if (inSession)
            {
                if (candle.High > _prevDayHigh)
                    _prevDayHigh = candle.High;

                if (candle.Low < _prevDayLow || _prevDayLow == 0)
                    _prevDayLow = candle.Low;

                _prevDayClose = candle.Close;
            }

            if (_newSessionWasStarted && inSession)
            {
                _ppSeries[bar] = _pp;
                _s1Series[bar] = _s1;
                _s2Series[bar] = _s2;
                _s3Series[bar] = _s3;

                _r1Series[bar] = _r1;
                _r2Series[bar] = _r2;
                _r3Series[bar] = _r3;

                _m1Series[bar] = _m1;
                _m2Series[bar] = _m2;
                _m3Series[bar] = _m3;
                _m4Series[bar] = _m4;

                if (_showText && Location == TextLocation.Right)
                    SetLabels(bar, DrawingText.TextAlign.Left);
            }

            if (_showText
                && _newSessionWasStarted
                && (!Labels.TryGetValue("pp" + _id, out var pivotLabel)
                    || pivotLabel.Bar < _lastNewSessionBar))
                SetLabels(bar, DrawingText.TextAlign.Right);

            if (inSession)
                _lastBar = bar;
        }

        protected override void OnInitialize()
        {
            RenderPeriodsFilter.PropertyChanged += (_, _) =>
            {
                RecalculateValues();
                RedrawChart();
            };
        }

        #endregion

        #region Private methods

        // PLAT-907: settings saved by older builds have no anchor and were made in the chart time.
        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            _timeAnchor = SessionTimeAnchors.ChartTime;
        }

        // A bar belongs to the custom session when its data interval [Time, LastTime]
        // overlaps the session window: it either starts inside the window or the window
        // opens somewhere within the bar (on timeframes whose grid is not aligned with
        // SessionBegin the session start falls in the middle of a bar). Anchoring the
        // whole bar to its start time instead makes the covered data range differ per
        // timeframe, which produces different pivot values on different timeframes.
        private bool InsideSession(int bar)
        {
            var candle = GetCandle(bar);
            var start = InstrumentInfo.GetAnchoredTime(candle.Time, TimeAnchor);

            if (IsInCustomSession(start.TimeOfDay))
                return true;

            return ContainsTimeOfDay(start, InstrumentInfo.GetAnchoredTime(candle.LastTime, TimeAnchor), _sessionBegin);
        }

        // The window is half-open [SessionBegin, SessionEnd) so that a bar starting
        // exactly at SessionEnd is not attached to the session; it wraps midnight when
        // SessionBegin > SessionEnd.
        private bool IsInCustomSession(TimeSpan timeOfDay)
        {
            if (_sessionBegin < _sessionEnd)
                return timeOfDay >= _sessionBegin && timeOfDay < _sessionEnd;

            return timeOfDay >= _sessionBegin || timeOfDay < _sessionEnd;
        }

        private void SeriesPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            try
            {
                foreach (var drawingText in Labels)
                {
                    if (drawingText.Value.Text == "PP")
                        drawingText.Value.Textcolor = ConvertColor(_ppSeries.Color);
                    else if (drawingText.Value.Text == "S1")
                        drawingText.Value.Textcolor = ConvertColor(_s1Series.Color);
                    else if (drawingText.Value.Text == "S2")
                        drawingText.Value.Textcolor = ConvertColor(_s2Series.Color);
                    else if (drawingText.Value.Text == "S3")
                        drawingText.Value.Textcolor = ConvertColor(_s3Series.Color);
                    else if (drawingText.Value.Text == "R1")
                        drawingText.Value.Textcolor = ConvertColor(_r1Series.Color);
                    else if (drawingText.Value.Text == "R2")
                        drawingText.Value.Textcolor = ConvertColor(_r2Series.Color);
                    else if (drawingText.Value.Text == "R3")
                        drawingText.Value.Textcolor = ConvertColor(_r3Series.Color);
                    else if (drawingText.Value.Text == "M1")
                        drawingText.Value.Textcolor = ConvertColor(_m1Series.Color);
                    else if (drawingText.Value.Text == "M2")
                        drawingText.Value.Textcolor = ConvertColor(_m2Series.Color);
                    else if (drawingText.Value.Text == "M3")
                        drawingText.Value.Textcolor = ConvertColor(_m3Series.Color);
                    else if (drawingText.Value.Text == "M4")
                        drawingText.Value.Textcolor = ConvertColor(_m4Series.Color);
                }
            }
            catch (Exception exception)
            {
                this.LogError("Pivots update colors error", exception);
            }
        }

        private void SetLabels(int bar, DrawingText.TextAlign align)
        {
            if (Labels is null)
                return;

            AddText("pp" + _id, "PP", true, bar, _pp, -3, 0, ConvertColor(_ppSeries.Color), Color.Transparent, Color.Transparent, _fontSize, align);
            AddText("s1" + _id, "S1", true, bar, _s1, -3, 0, ConvertColor(_s1Series.Color), Color.Transparent, Color.Transparent, _fontSize, align);
            AddText("s2" + _id, "S2", true, bar, _s2, -3, 0, ConvertColor(_s2Series.Color), Color.Transparent, Color.Transparent, _fontSize, align);
            AddText("s3" + _id, "S3", true, bar, _s3, -3, 0, ConvertColor(_s3Series.Color), Color.Transparent, Color.Transparent, _fontSize, align);
            AddText("r1" + _id, "R1", true, bar, _r1, -3, 0, ConvertColor(_r1Series.Color), Color.Transparent, Color.Transparent, _fontSize, align);
            AddText("r2" + _id, "R2", true, bar, _r2, -3, 0, ConvertColor(_r2Series.Color), Color.Transparent, Color.Transparent, _fontSize, align);
            AddText("r3" + _id, "R3", true, bar, _r3, -3, 0, ConvertColor(_r3Series.Color), Color.Transparent, Color.Transparent, _fontSize, align);

            AddText("m1" + _id, "M1", true, bar, _m1, -3, 0, ConvertColor(_m1Series.Color), Color.Transparent, Color.Transparent, _fontSize, align);
            AddText("m2" + _id, "M2", true, bar, _m2, -3, 0, ConvertColor(_m2Series.Color), Color.Transparent, Color.Transparent, _fontSize, align);
            AddText("m3" + _id, "M3", true, bar, _m3, -3, 0, ConvertColor(_m3Series.Color), Color.Transparent, Color.Transparent, _fontSize, align);
            AddText("m4" + _id, "M4", true, bar, _m4, -3, 0, ConvertColor(_m4Series.Color), Color.Transparent, Color.Transparent, _fontSize, align);
        }

        private void RemoveLabels(int id)
        {
            Labels.Remove("pp" + id);
            Labels.Remove("s1" + id);
            Labels.Remove("s2" + id);
            Labels.Remove("s3" + id);
            Labels.Remove("r1" + id);
            Labels.Remove("r2" + id);
            Labels.Remove("r3" + id);
            Labels.Remove("m1" + id);
            Labels.Remove("m2" + id);
            Labels.Remove("m3" + id);
            Labels.Remove("m4" + id);
        }

        private Color ConvertColor(CrossColor cl)
        {
            return Color.FromArgb(cl.A, cl.R, cl.G, cl.B);
        }

        private DateTime GetH4PeriodStart(DateTime time)
        {
            var period = TimeSpan.FromHours(4);

            if (!UseCustomSession)
                return DataProvider?.GetCustomStartTime(time, period) ?? GetBeginTime(time, 240);

            var localTime = InstrumentInfo.GetAnchoredTime(time, TimeAnchor);
            var sessionStart = localTime.Date.Add(_sessionBegin);

            if (localTime < sessionStart)
                sessionStart = sessionStart.AddDays(-1);

            var periodsSinceSessionStart = (localTime - sessionStart).Ticks / period.Ticks;

            return sessionStart.AddTicks(periodsSinceSessionStart * period.Ticks);
        }

        private bool IsNewH4Period(int bar)
        {
            return GetH4PeriodStart(GetCandle(bar).Time) != GetH4PeriodStart(GetCandle(bar - 1).Time);
        }

        private bool IsFirstBarPeriodStart()
        {
            var time = GetCandle(0).Time;

            if (UseCustomSession)
            {
                switch (PivotRange)
                {
                    case Period.Daily:
                        // Bar 0 anchors its period when no in-session data can precede
                        // it: it opens exactly at the session start or outside the
                        // session window (the session then opens at bar 0 or later,
                        // possibly in the middle of it on coarse timeframes).
                        var timeOfDay = InstrumentInfo.GetAnchoredTime(time, TimeAnchor).TimeOfDay;
                        return timeOfDay == _sessionBegin || !IsInCustomSession(timeOfDay);
                    case Period.Weekly:
                    case Period.Monthly:
                        // Custom week/month periods have no reliable first-bar anchor.
                        return false;
                }
            }

            if (GetLastTradingTimeBeforeFirstBar() is not { } prevTime)
                return false;

            return IsPeriodStart(prevTime, time);
        }

        // Mirrors the boundary checks IsNeSession() applies between two real bars, fed with
        // the time a previous bar would have if the history were loaded deeper.
        private bool IsPeriodStart(DateTime prevTime, DateTime time)
        {
            switch (PivotRange)
            {
                case Period.M1:
                    return isnewsession(1, prevTime, time);
                case Period.M5:
                    return isnewsession(5, prevTime, time);
                case Period.M10:
                    return isnewsession(10, prevTime, time);
                case Period.M15:
                    return isnewsession(15, prevTime, time);
                case Period.M30:
                    return isnewsession(30, prevTime, time);
                case Period.Hourly:
                    return time.Hour != prevTime.Hour;
                case Period.H4:
                    return GetH4PeriodStart(prevTime) != GetH4PeriodStart(time);
                case Period.Daily:
                    return DataProvider?.IsNewSession(prevTime, time) is true;
                case Period.Weekly:
                    return DataProvider?.IsNewWeek(prevTime, time) is true;
                case Period.Monthly:
                    return DataProvider?.IsNewMonth(prevTime, time) is true;
            }

            return false;
        }

        // The chart holds no data before the first bar, so the previous trading moment is
        // recovered from the trading-session schedule: step back across the non-trading gap
        // and narrow down to the last trading minute before it.
        private DateTime? GetLastTradingTimeBeforeFirstBar()
        {
            if (DataProvider is null)
                return null;

            var barTime = GetCandle(0).Time;
            var probe = barTime.AddSeconds(-1);

            if (IsTradingTime(probe))
                return probe; // the first bar is not at a session start (or sessions are contiguous)

            var searchLimit = barTime.AddDays(-_maxNonTradingGapDays);

            for (probe -= _gapProbeStep; probe >= searchLimit; probe -= _gapProbeStep)
            {
                if (!IsTradingTime(probe))
                    continue;

                // Minute-grid periods (M1..H4) compare minute-precise begin times, so move
                // up to the last trading minute before the gap.
                while (probe.AddMinutes(1) < barTime && IsTradingTime(probe.AddMinutes(1)))
                    probe = probe.AddMinutes(1);

                return probe;
            }

            return null;
        }

        // The session-aware daily open of a time inside a working block is that block's
        // start (in the past); for a time inside a non-trading gap it is the next block's
        // start (in the future).
        private bool IsTradingTime(DateTime time)
        {
            return DataProvider!.GetCustomStartTime(time, TimeSpan.FromDays(1)) <= time;
        }

        private bool IsNeSession(int bar)
        {
            if (bar == 0)
                return true;

            switch (PivotRange)
            {
                case Period.M1:
                    return isnewsession(1, bar);
                case Period.M5:
                    return isnewsession(5, bar);
                case Period.M10:
                    return isnewsession(10, bar);
                case Period.M15:
                    return isnewsession(15, bar);
                case Period.M30:
                    return isnewsession(30, bar);
                case Period.Hourly:
                    return GetCandle(bar).Time.Hour != GetCandle(bar - 1).Time.Hour;
                case Period.H4:
                    return IsNewH4Period(bar);
                case Period.Daily:
                    return UseCustomSession ? IsNewCustomSession(bar) : IsNewSession(bar);
                case Period.Weekly:
                    return UseCustomSession ? IsNewCusomWeek(bar) : IsNewWeek(bar);
                case Period.Monthly:
                    return UseCustomSession ? IsNewCusomMonth(bar) : IsNewMonth(bar);
            }

            return false;
        }

        private bool IsNewCusomMonth(int bar)
        {
            for (var i = _lastBar + 1; i <= bar; i++)
            {
                if (IsNewMonth(i))
                    return true;
            }

            return false;
        }

        private bool IsNewCusomWeek(int bar)
        {
            for (var i = _lastBar + 1; i <= bar; i++)
            {
                if (IsNewWeek(i))
                    return true;
            }

            return false;
        }

        // The custom session opens when a moment with time of day == SessionBegin falls
        // between the previous bar's data and this bar's data. Comparing the two bars'
        // in-session flags instead misses the boundary both on timeframes whose grid is
        // not aligned with SessionBegin (the detected bar starts before the window and
        // used to be rejected as out-of-session, so coarse timeframes never opened a
        // period) and on instruments whose data stops exactly at SessionEnd and resumes
        // at SessionBegin (both bars are in-session, no transition).
        private bool IsNewCustomSession(int bar)
        {
            if (!InsideSession(bar))
                return false;

            var end = InstrumentInfo.GetAnchoredTime(GetCandle(bar).LastTime, TimeAnchor);
            var prevEnd = InstrumentInfo.GetAnchoredTime(GetCandle(bar - 1).LastTime, TimeAnchor);

            return ContainsTimeOfDay(prevEnd, end, _sessionBegin);
        }

        private bool isnewsession(int tf, int bar)
        {
            return isnewsession(tf, GetCandle(bar - 1).Time, GetCandle(bar).Time);
        }

        private bool isnewsession(int tf, DateTime prevTime, DateTime time)
        {
            return (GetBeginTime(time, tf) - GetBeginTime(prevTime, tf)).TotalMinutes >= tf;
        }

        private DateTime GetBeginTime(DateTime tim, int period)
        {
            var tim2 = tim;
            tim2 = tim2.AddMilliseconds(-tim2.Millisecond);
            tim2 = tim2.AddSeconds(-tim2.Second);
            var begin = Convert.ToInt32((tim2 - new DateTime()).TotalMinutes % period);
            var res = tim2.AddMinutes(-begin).AddMilliseconds(-tim2.Millisecond).AddSeconds(-tim2.Second);
            return res;
        }

        #endregion

        #region Private static methods

        // True when a moment with the given time of day exists within (from, to].
        private static bool ContainsTimeOfDay(DateTime from, DateTime to, TimeSpan timeOfDay)
        {
            if (to - from >= TimeSpan.FromDays(1))
                return true;

            var candidate = from.Date.Add(timeOfDay);

            if (candidate <= from)
                candidate = candidate.AddDays(1);

            return candidate <= to;
        }

        #endregion
    }
}
