namespace ATAS.Indicators.Technical;

using System;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Drawing;
using System.Globalization;
using System.Reflection;
using System.Runtime.Serialization;

using ATAS.Indicators.Drawing;

using OFT.Attributes;
using OFT.Localization;
using OFT.Rendering.Context;
using OFT.Rendering.Settings;
using OFT.Rendering.Tools;

using Color = System.Drawing.Color;

[DisplayName("Daily Lines")]
[Display(ResourceType = typeof(Strings), Description = nameof(Strings.DailyLinesDescription))]
[HelpLink("https://help.atas.net/support/solutions/articles/72000602284")]
public class DailyLines : Indicator, ISessionTimeAnchorIndicator
{
	#region Nested types

	private class SessionRange
	{
		#region Properties

		public int OpenBar { get; private set; } = -1;

		public decimal OpenPrice { get; private set; }

		public int HighBar { get; private set; }

		public decimal HighPrice { get; private set; } = decimal.MinValue;

		public int LowBar { get; private set; }

		public decimal LowPrice { get; private set; } = decimal.MaxValue;

		public int CloseBar { get; private set; }

		public decimal ClosePrice { get; private set; }

		public decimal PreviousClosePrice { get; }

		public bool HasPreviousClose { get; }

		public bool IsFinished { get; set; }

		#endregion

		#region ctor

		public SessionRange()
		{
		}

		public SessionRange(IndicatorCandle candle, int bar, decimal? previousClosePrice)
		{
			OpenBar = CloseBar = HighBar = LowBar = bar;
			OpenPrice = candle.Open;
			HighPrice = candle.High;
			LowPrice = candle.Low;
			ClosePrice = candle.Close;

			if (previousClosePrice.HasValue)
			{
				PreviousClosePrice = previousClosePrice.Value;
				HasPreviousClose = true;
			}
		}

		#endregion

		internal void IncCandle(IndicatorCandle candle, int bar)
		{
			if (OpenBar < 0)
			{
				OpenPrice = candle.Open;
				OpenBar = bar;
			}

			if (candle.High > HighPrice)
			{
				HighPrice = candle.High;
				HighBar = bar;
			}

			if (candle.Low < LowPrice)
			{
				LowPrice = candle.Low;
				LowBar = bar;
			}

			ClosePrice = candle.Close;
			CloseBar = bar;
		}
	}

	[Serializable]
	[Obfuscation(Feature = "renaming", ApplyToMembers = true, Exclude = true)]
	public enum PeriodType
	{
		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.CurrentDay))]
		CurrentDay,

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.PreviousDay))]
		PreviousDay,

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.CurrentWeek))]
		CurrenWeek,

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.PreviousWeek))]
		PreviousWeek,

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.CurrentMonth))]
		CurrentMonth,

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.PreviousMonth))]
		PreviousMonth
	}

	#endregion

	#region Fields

	private readonly RenderFont _axisFont = new("Arial", 9);
	private readonly FontSetting _fontSetting = new("Arial", 9);

	[Browsable(false)]
	public readonly RenderStringFormat _format = new()
	{
		Alignment = StringAlignment.Near,
		LineAlignment = StringAlignment.Center,
		Trimming = StringTrimming.EllipsisCharacter
	};

	private bool _customSession;
	private int _days = 60;
	private bool _drawOverChart;
	private bool _newWeekWait;
	private bool _newSessionWait;
	private PeriodType _per = PeriodType.PreviousDay;
	private SessionRange _prevSessionRange;
	private SessionRange _sessionRange;
	private bool _showText = true;
	private int _lastDefaultSession;

	#endregion

	#region Properties

	#region Calculation

	[Browsable(false)]
	[Display(ResourceType = typeof(Strings), GroupName = nameof(Strings.Calculation), Name = nameof(Strings.DaysLookBack), Order = int.MaxValue,
		Description = nameof(Strings.DaysLookBackDescription))]
	[Range(1, 1000)]
	public int Days
	{
		get => _days;
		set
		{
			_days = value;
			RecalculateValues();
		}
	}

    #endregion

	#region Filters

    [Parameter]
    [Tab(TabName = nameof(Strings.Data), TabOrder = 0, ResourceType = typeof(Strings))]
    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Period), GroupName = nameof(Strings.Filters),
        Description = nameof(Strings.PeriodDescription), Order = 110)]
    public PeriodType Period
    {
        get => _per;
        set
        {
            _per = value;
            RecalculateValues();
        }
    }

    [Tab(TabName = nameof(Strings.Data), TabOrder = 0, ResourceType = typeof(Strings))]
    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.CustomSession), GroupName = nameof(Strings.Filters),
        Description = nameof(Strings.IsCustomSessionDescription), Order = 120)]
    public bool CustomSession
    {
        get => _customSession;
        set
        {
            _customSession = value;
            FilterStartTime.Enabled = FilterEndTime.Enabled = TimeAnchorFilter.Enabled = _customSession;
            RecalculateValues();
        }
    }

    [Tab(TabName = nameof(Strings.Data), TabOrder = 0, ResourceType = typeof(Strings))]
    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.SessionBegin), GroupName = nameof(Strings.Filters),
        Description = nameof(Strings.SessionBeginDescription), Order = 120)]
    public FilterTimeSpan FilterStartTime { get; set; } = new(false);

    [Browsable(false)]
    public TimeSpan StartTime
    {
        get => FilterStartTime.Value;
        set => FilterStartTime.Value = value;
    }

    [Tab(TabName = nameof(Strings.Data), TabOrder = 0, ResourceType = typeof(Strings))]
    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.SessionEnd), GroupName = nameof(Strings.Filters),
        Description = nameof(Strings.SessionEndDescription), Order = 120)]
    public FilterTimeSpan FilterEndTime { get; set; } = new(false);

    [Browsable(false)]
    public TimeSpan EndTime
    {
        get => FilterEndTime.Value;
        set => FilterEndTime.Value = value;
    }

    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.SessionTimeAnchor), GroupName = nameof(Strings.Filters),
        Description = nameof(Strings.SessionTimeAnchorDescription), Order = 121)]
    // PLAT-907: a new indicator anchors its session to the exchange time (product, 17.12.2026); OnDeserializing keeps the chart time of settings saved without the anchor.
    public FilterEnum<SessionTimeAnchors> TimeAnchorFilter { get; set; } = new(false) { Value = SessionTimeAnchors.ExchangeTime };

    SessionTimeAnchors? ISessionTimeAnchorIndicator.TimeAnchor => CustomSession ? TimeAnchorFilter?.Value : null;

    #endregion

    #region Show

    [Tab(TabName = nameof(Strings.Visualization), TabOrder = 1, ResourceType = typeof(Strings))]
    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Text), GroupName = nameof(Strings.Show),
        Description = nameof(Strings.IsNeedShowLabelDescription), Order = 200)]
    public bool ShowText
    {
        get => _showText;
        set
        {
            _showText = value;
            TextSize.Enabled = _showText;
            RecalculateValues();
        }
    }

    [Range(5, 30)]
    [Tab(TabName = nameof(Strings.Visualization), TabOrder = 1, ResourceType = typeof(Strings))]
    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.TextSize), GroupName = nameof(Strings.Show),
        Description = nameof(Strings.FontSizeDescription), Order = 205)]
    public FilterInt TextSize { get; set; } = new(false);

    /// <summary>
    /// Color of the level labels on the chart. <see langword="null"/> means "Auto": each label takes the color of its line,
    /// as before the setting existed, so templates and workspaces saved without it read as Auto.
    /// The price on the price scale is not affected.
    /// </summary>
    [Tab(TabName = nameof(Strings.Visualization), TabOrder = 1, ResourceType = typeof(Strings))]
    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.TextColor), GroupName = nameof(Strings.Show),
        Description = nameof(Strings.DailyLinesTextColorDescription), Order = 207)]
    public CrossColor? TextColor { get; set; }

    [Tab(TabName = nameof(Strings.Visualization), TabOrder = 1, ResourceType = typeof(Strings))]
    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.ShowPriceLabels), GroupName = nameof(Strings.Show),
        Description = nameof(Strings.ShowSelectedPriceOnPriceAxisDescription), Order = 210)]
    public bool ShowPrice { get; set; } = true;

    [Tab(TabName = nameof(Strings.Visualization), TabOrder = 1, ResourceType = typeof(Strings))]
    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.FirstBar), GroupName = nameof(Strings.Show),
        Description = nameof(Strings.FirstBarDescription), Order = 220)]
    public bool DrawFromBar { get; set; }

    [Tab(TabName = nameof(Strings.Visualization), TabOrder = 1, ResourceType = typeof(Strings))]
    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.AbovePrice), GroupName = nameof(Strings.Show),
        Description = nameof(Strings.DrawAbovePriceDescription), Order = 230)]
    public bool DrawOverChart
    {
        get => _drawOverChart;
        set => _drawOverChart = DrawAbovePrice = value;
    }

    #endregion

    #region Half Gap

    [Tab(TabName = nameof(Strings.Visualization), TabOrder = 1, ResourceType = typeof(Strings))]
    [Display(Name = "Show Half Gap", GroupName = "Half Gap", Description = "Shows the midpoint between the period open and the previous period close.", Order = 300)]
    public bool ShowHalfGap { get; set; }

    #endregion

    #region Open

    [Tab(TabName = nameof(Strings.Visualization), TabOrder = 1, ResourceType = typeof(Strings))]
    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Line), GroupName = nameof(Strings.Open),
        Description = nameof(Strings.PenSettingsDescription), Order = 310)]
    public PenSettings OpenPen { get; set; } = new() { Color = DefaultColors.Red.Convert(), Width = 2 };

    [Tab(TabName = nameof(Strings.Visualization), TabOrder = 1, ResourceType = typeof(Strings))]
    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Text), GroupName = nameof(Strings.Open), Description = nameof(Strings.LabelTextDescription),
        Order = 315)]
    public string OpenText { get; set; }

    #endregion

    #region Close

    [Tab(TabName = nameof(Strings.Visualization), TabOrder = 1, ResourceType = typeof(Strings))]
    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Line), GroupName = nameof(Strings.Close),
        Description = nameof(Strings.PenSettingsDescription), Order = 320)]
    public PenSettings ClosePen { get; set; } = new() { Color = DefaultColors.Red.Convert(), Width = 2 };

    [Tab(TabName = nameof(Strings.Visualization), TabOrder = 1, ResourceType = typeof(Strings))]
    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Text), GroupName = nameof(Strings.Close), Description = nameof(Strings.LabelTextDescription),
        Order = 325)]
    public string CloseText { get; set; }

    #endregion

    #region High

    [Tab(TabName = nameof(Strings.Visualization), TabOrder = 1, ResourceType = typeof(Strings))]
    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Line), GroupName = nameof(Strings.High),
        Description = nameof(Strings.PenSettingsDescription), Order = 330)]
    public PenSettings HighPen { get; set; } = new() { Color = DefaultColors.Red.Convert(), Width = 2 };

    [Tab(TabName = nameof(Strings.Visualization), TabOrder = 1, ResourceType = typeof(Strings))]
    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Text), GroupName = nameof(Strings.High), Description = nameof(Strings.LabelTextDescription),
        Order = 335)]
    public string HighText { get; set; }

    #endregion

    #region Low

    [Tab(TabName = nameof(Strings.Visualization), TabOrder = 1, ResourceType = typeof(Strings))]
    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Line), GroupName = nameof(Strings.Low), Description = nameof(Strings.PenSettingsDescription),
        Order = 340)]
    public PenSettings LowPen { get; set; } = new() { Color = DefaultColors.Red.Convert(), Width = 2 };

    [Tab(TabName = nameof(Strings.Visualization), TabOrder = 1, ResourceType = typeof(Strings))]
    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Text), GroupName = nameof(Strings.Low), Description = nameof(Strings.LabelTextDescription),
        Order = 345)]
    public string LowText { get; set; }

    #endregion

    #region Misc

    [Tab(TabName = nameof(Strings.Visualization), TabOrder = 1, ResourceType = typeof(Strings))]
    [Display(Name = "Line Half Gap", GroupName = "Misc", Description = "Half Gap line settings.", Order = 350)]
    public PenSettings HalfGapPen { get; set; } = new() { Color = DefaultColors.Red.Convert(), Width = 2 };

    [Tab(TabName = nameof(Strings.Visualization), TabOrder = 1, ResourceType = typeof(Strings))]
    [Display(Name = "Text Half Gap", GroupName = "Misc", Description = "Half Gap label text.", Order = 355)]
    public string HalfGapText { get; set; }

    #endregion

    #endregion

    #region ctor

    public DailyLines()
		: base(true)
	{
		DenyToChangePanel = true;
		EnableCustomDrawing = true;
		SubscribeToDrawingEvents(DrawingLayouts.Historical);
		DrawAbovePrice = true;

		DataSeries[0].IsHidden = true;
		((ValueDataSeries)DataSeries[0]).VisualType = VisualMode.Hide;

		FilterStartTime.PropertyChanged += OnFilterPropertyChanged;
		FilterEndTime.PropertyChanged += OnFilterPropertyChanged;
		TimeAnchorFilter.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == nameof(FilterEnum<SessionTimeAnchors>.Value) && _customSession)
			{
				RecalculateValues();
				RedrawChart();
			}
		};
		TextSize.PropertyChanged += OnFilterPropertyChanged;

		TextSize.Enabled = ShowText;
		TextSize.Value = _fontSetting.Size;
	}

	#endregion

	#region Protected methods

	protected override void OnRender(RenderContext context, DrawingLayouts layout)
	{
		if (ChartInfo is null)
			return;

		var isCurrent = Period is PeriodType.CurrentDay or PeriodType.CurrenWeek or PeriodType.CurrentMonth;

		if (isCurrent && _lastDefaultSession > _sessionRange.OpenBar && _sessionRange.IsFinished)
		{
			DrawMessage(context);
			return;
		}

		var isWaitingForCustomSession = CustomSession
			&& Period is PeriodType.PreviousDay
			&& _lastDefaultSession > _sessionRange.OpenBar
			&& _sessionRange.IsFinished;

		var range = isCurrent || isWaitingForCustomSession
			? _sessionRange
			: _prevSessionRange;

		var periodStr = Period switch
		{
			PeriodType.CurrentDay => "Curr. Day",
			PeriodType.PreviousDay => "Prev. Day",
			PeriodType.CurrenWeek => "Curr. Week",
			PeriodType.PreviousWeek => "Prev. Week",
			PeriodType.CurrentMonth => "Curr. Month",
			PeriodType.PreviousMonth => "Prev. Month",
			_ => throw new ArgumentOutOfRangeException()
		};

		var high = ChartInfo.PriceChartContainer.High;
		var low = ChartInfo.PriceChartContainer.Low;

		if (range.OpenPrice >= low && range.OpenPrice <= high)
			DrawLevel(context, OpenPen, range.OpenBar, range.OpenPrice, OpenText, "Open", periodStr);

		if (range.HighPrice >= low && range.HighPrice <= high)
			DrawLevel(context, HighPen, range.HighBar, range.HighPrice, HighText, "High", periodStr);

		if (range.LowPrice >= low && range.LowPrice <= high)
			DrawLevel(context, LowPen, range.LowBar, range.LowPrice, LowText, "Low", periodStr);

		if (range.IsFinished && range.ClosePrice >= low && range.ClosePrice <= high)
			DrawLevel(context, ClosePen, range.CloseBar, range.ClosePrice, CloseText, "Close", periodStr);

		if (ShowHalfGap && range.HasPreviousClose)
		{
			var halfGap = (range.OpenPrice + range.PreviousClosePrice) / 2;

			if (halfGap >= low && halfGap <= high)
				DrawLevel(context, HalfGapPen, range.OpenBar, halfGap, HalfGapText, "Half Gap", periodStr);
		}
	}

	protected override void OnRecalculate()
	{
		_prevSessionRange = new SessionRange();
		_sessionRange = new SessionRange();
		_newSessionWait = false;
		_newWeekWait = false;
	}

	/// <summary>
	/// Determines if a new custom session starts at the specified bar.
	/// Uses a two-phase detection to correctly handle gaps (e.g., weekends):
	/// 1. First, a new default session must be detected (sets _newSessionWait = true)
	/// 2. Then, the custom session start time must fall within the current bar
	/// This prevents false triggers when custom session time falls within weekend gaps.
	/// </summary>
	protected new bool IsNewSession(int bar)
	{
		var isNewDefault = base.IsNewSession(bar);

		if (!CustomSession)
			return isNewDefault;

		// Phase 1: Track when a new default (exchange) session starts
		if (isNewDefault)
			_newSessionWait = true;

		var candle = GetCandle(bar);

		var startTime = InstrumentInfo.GetAnchoredTime(candle.Time, TimeAnchorFilter.Value).TimeOfDay;
		var endTime = InstrumentInfo.GetAnchoredTime(candle.LastTime, TimeAnchorFilter.Value).TimeOfDay;

		// Phase 2: Check if custom session start time falls within this bar
		bool isNewCustomSession;

		if (bar == 0)
		{
			// First bar: check if custom start time is within bar's time range
			if (startTime <= endTime)
				isNewCustomSession = FilterStartTime.Value >= startTime && FilterStartTime.Value <= endTime;
			else
				isNewCustomSession = FilterStartTime.Value >= startTime || FilterStartTime.Value <= endTime;
		}
		else
		{
			// Check if custom start time falls inside current bar
			var insideBar = (startTime <= endTime && FilterStartTime.Value >= startTime && FilterStartTime.Value <= endTime)
				||
				(startTime > endTime && (FilterStartTime.Value >= startTime || FilterStartTime.Value <= endTime));

			if (insideBar)
			{
				isNewCustomSession = true;
			}
			else
			{
				// Check if custom start time falls in the gap between previous bar and current bar
				var prevCandle = GetCandle(bar - 1);
				startTime = InstrumentInfo.GetAnchoredTime(prevCandle.LastTime, TimeAnchorFilter.Value).TimeOfDay;
				endTime = InstrumentInfo.GetAnchoredTime(candle.Time, TimeAnchorFilter.Value).TimeOfDay;

				if (startTime <= endTime)
					isNewCustomSession = FilterStartTime.Value >= startTime && FilterStartTime.Value <= endTime;
				else
					isNewCustomSession = FilterStartTime.Value >= startTime || FilterStartTime.Value <= endTime;
			}
		}

		// Only trigger new session when BOTH conditions are met:
		// - Default session has changed (we're in a new trading day)
		// - Custom session start time is reached
		if (!isNewCustomSession || !_newSessionWait)
			return false;

		_newSessionWait = false;
		return true;
	}

	protected new bool IsNewWeek(int bar)
	{
		var isNew = base.IsNewWeek(bar);

		if (!CustomSession)
			return isNew;

		if (isNew)
			_newWeekWait = true;

		if (!InsideSession(bar) || !_newWeekWait)
			return false;

		_newWeekWait = false;
		return true;
	}

	protected override void OnCalculate(int bar, decimal value)
	{
		var candle = GetCandle(bar);

		if (base.IsNewSession(bar))
			_lastDefaultSession = bar;

		if (bar != _sessionRange.OpenBar)
		{
			var isNewPeriod = IsNewPeriod(bar);

			if (isNewPeriod)
			{
				if (_sessionRange.OpenBar >= 0)
				{
					_sessionRange.IsFinished = true;
					_prevSessionRange = _sessionRange;
				}

				var previousClosePrice = _prevSessionRange.OpenBar >= 0
					? _prevSessionRange.ClosePrice
					: (decimal?)null;

				_sessionRange = new SessionRange(candle, bar, previousClosePrice);
            }
			else
			{
				if (Period is PeriodType.CurrentDay or PeriodType.PreviousDay)
				{
                    if (InsideSession(bar))
					{
						_sessionRange.IncCandle(candle, bar);
					}
					else 
					{
						if (_sessionRange.OpenBar >= 0)
							_sessionRange.IsFinished = true;
					}
				}
				else
				{
					// With a custom session, the bars between the start of a new week and the
					// session start belong to the new week, which has not opened yet: they must
					// not extend the previous week.
					if (_sessionRange.OpenBar >= 0 && !_newWeekWait)
						_sessionRange.IncCandle(candle, bar);
				}
			}
		}
		else
		{
			if (Period is PeriodType.CurrentDay or PeriodType.PreviousDay)
			{
				if (InsideSession(bar))
				{
					_sessionRange.IncCandle(candle, bar);
				}
				else
				{
					if (_sessionRange.OpenBar >= 0)
						_sessionRange.IsFinished = true;
				}
			}
			else
			{
				if (_sessionRange.OpenBar >= 0)
					_sessionRange.IncCandle(candle, bar);
			}
		}
    }

	#endregion

	#region Private methods

	// PLAT-907: settings saved by older builds have no anchor and were made in the chart time.
	[OnDeserializing]
	private void OnDeserializing(StreamingContext context)
	{
		TimeAnchorFilter?.SetValueSilently(SessionTimeAnchors.ChartTime);
	}

	private bool InsideSession(int bar)
	{
		if (!CustomSession)
			return true;

		if (FilterStartTime.Value == FilterEndTime.Value)
			return true;

		var candle = GetCandle(bar);

		var sessionStart = FilterStartTime.Value;
		var sessionEnd = FilterEndTime.Value;

		var startTime = InstrumentInfo.GetAnchoredTime(candle.Time, TimeAnchorFilter.Value).TimeOfDay;
		var endTime = InstrumentInfo.GetAnchoredTime(candle.LastTime, TimeAnchorFilter.Value).TimeOfDay;

		if (sessionStart < sessionEnd)
		{
			return (startTime >= sessionStart && startTime <= sessionEnd) ||
				(endTime >= sessionStart && endTime <= sessionEnd) ||
				(startTime <= sessionStart && endTime >= sessionEnd);
		}

		return startTime >= sessionStart || endTime >= sessionStart ||
			startTime <= sessionEnd || endTime <= sessionEnd;
	}

	private bool IsNewPeriod(int bar)
	{
		return Period switch
		{
			PeriodType.CurrentDay or PeriodType.PreviousDay => IsNewSession(bar),
			PeriodType.CurrenWeek or PeriodType.PreviousWeek => IsNewWeek(bar),
			PeriodType.CurrentMonth or PeriodType.PreviousMonth => IsNewMonth(bar),
			_ => false
		};
	}

	private void OnFilterPropertyChanged(object sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName != "Value")
			return;

		if (sender.Equals(FilterStartTime))
		{
			RecalculateValues();
			RedrawChart();
		}
		else if (sender.Equals(FilterEndTime))
		{
			RecalculateValues();
			RedrawChart();
		}
		else if (sender.Equals(TextSize))
		{
			_fontSetting.Size = TextSize.Value;
			RedrawChart();
		}
	}

	private void DrawString(RenderContext context, RenderFont font, string renderText, int yPrice, Color color)
	{
		var textSize = context.MeasureString(renderText, font);
		context.DrawString(renderText, font, color, Container.Region.Right - textSize.Width - 5, yPrice - textSize.Height);
	}

	private void DrawPrice(RenderContext context, decimal price, RenderPen pen)
	{
		var y = ChartInfo.GetYByPrice(price, false);

		if (y + 8 > Container.Region.Height)
			return;

		var renderText = price.ToString(CultureInfo.InvariantCulture);
		var size = context.MeasureString(renderText, _axisFont);
		var priceHeight = size.Height / 2;
		var x = Container.Region.Right;

		var points = new Point[5];
		points[0] = new Point(x, y);
		points[1] = new Point(x + priceHeight, y - priceHeight);
		points[2] = new Point(x + size.Width + 2 * priceHeight, y - priceHeight);
		points[3] = new Point(points[2].X, y + priceHeight + 1);
		points[4] = new Point(x + priceHeight, y + priceHeight + 1);

		var textRect = new Rectangle(points[1], new Size(size.Width + priceHeight, 2 * priceHeight));
		context.FillPolygon(pen.Color, points);
		context.DrawString(renderText, _axisFont, Color.White, textRect, _format);
	}

	private void DrawLevel(RenderContext context, PenSettings pen, int bar, decimal price, string text, string ohlc, string periodStr)
	{
		if (DrawFromBar && bar > LastVisibleBarNumber)
			return;
		
		var x1 = DrawFromBar ? ChartInfo.GetXByBar(bar) : 0;
		var x2 = Container.Region.Right;
		var y = ChartInfo.GetYByPrice(price, false);
		context.DrawLine(pen.RenderObject, x1, y, x2, y);

		var offset = 3;
		var renderText = string.IsNullOrEmpty(text) ? $"{periodStr} {ohlc}" : text;

		if (ShowText)
			DrawString(context, _fontSetting.RenderObject, renderText, y - offset, TextColor?.Convert() ?? pen.RenderObject.Color);

		if (ShowPrice)
		{
			var bounds = context.ClipBounds;
			context.ResetClip();
			context.SetTextRenderingHint(RenderTextRenderingHint.Aliased);
			DrawPrice(context, price, pen.RenderObject);
			context.SetTextRenderingHint(RenderTextRenderingHint.AntiAlias);
			context.SetClip(bounds);
		}
	}

	private void DrawMessage(RenderContext g)
	{
		var text = Strings.CustomSessionInactive;

		var textSize = g.MeasureString(text, ChartInfo.PriceAxisFont);

		var rect = new Rectangle(Container.Region.X, Container.Region.Bottom - textSize.Height, textSize.Width, textSize.Height);
		g.DrawString(text, ChartInfo.PriceAxisFont, DefaultColors.Red, rect);
	}

	#endregion
}
