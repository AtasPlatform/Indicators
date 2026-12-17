namespace ATAS.Indicators.Technical;

using ATAS.Indicators.Technical.Extensions;
using OFT.Attributes;
using OFT.Localization;
using System;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Runtime.Serialization;

[DisplayName("VWAP/TWAP")]
[Category(IndicatorCategories.VolumeOrderFlow)]
[Display(ResourceType = typeof(Strings), Description = nameof(Strings.VWAPDescription))]
[HelpLink("https://help.atas.net/support/solutions/articles/72000602503")]
public class VWAP : Indicator, IBidAskVolumeDependent, ISessionTimeAnchorIndicator
{
    #region Nested types

    public enum VWAPMode
    {
        VWAP = 0,
        TWAP = 1
    }

    public enum VWAPPeriodType
    {
        M15,
        M30,
        Hourly,
        H4,
        Daily,
        Weekly,
        Monthly,
        All,
        Custom
    }

    public enum VolumeType
    {
        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Total))]
        Total,
        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Bid))]
        Bid,
        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Ask))]
        Ask
    }

    #endregion

    #region Fields

    private static readonly VisualMode _upperLowerDefaultMode = VisualMode.Hide;
    private static readonly CrossColor _upperLowerDefaultColor = GetColorFromHex("#FF00BCD4");
    private static readonly CrossColor _upperFillDefaultColor = GetColorFromHex("#40C30101");
    private static readonly CrossColor _middleFillDefaultColor = GetColorFromHex("#40808080");
    private static readonly CrossColor _lowerFillDefaultColor = GetColorFromHex("#4000FF00");

    private readonly ValueDataSeries _lower = new("Lower", Strings.LowerStd1)
    {
        Color = _upperLowerDefaultColor,
        VisualType = _upperLowerDefaultMode
    };

    private readonly ValueDataSeries _lower1 = new("Lower1", Strings.LowerStd2)
    {
        Color = _upperLowerDefaultColor,
        VisualType = _upperLowerDefaultMode
    };

    private readonly ValueDataSeries _lower2 = new("Lower2", Strings.LowerStd3)
    {
        Color = _upperLowerDefaultColor,
        VisualType = _upperLowerDefaultMode
    };

    private readonly ValueDataSeries _upper = new("Upper", Strings.UpperStd1)
    {
        Color = _upperLowerDefaultColor,
        VisualType = _upperLowerDefaultMode
    };

    private readonly ValueDataSeries _upper1 = new("Upper1", Strings.UpperStd2)
    {
        Color = _upperLowerDefaultColor,
        VisualType = _upperLowerDefaultMode
    };

    private readonly ValueDataSeries _upper2 = new("Upper2", Strings.UpperStd3)
    {
        Color = _upperLowerDefaultColor,
        VisualType = _upperLowerDefaultMode
    };

    private readonly RangeDataSeries _lower2Background = new("Lower2Background", Strings.LowerFill2)
    {
        RangeColor = _lowerFillDefaultColor,
        DrawAbovePrice = false,
        Visible = false
    };

    private readonly RangeDataSeries _lower2BackgroundRes = new("Lower2BackgroundRes", "Lower Fill 2 res")
    {
        RangeColor = _lowerFillDefaultColor,
        DrawAbovePrice = false,
        Visible = false,
        IsHidden = true
    };

    private readonly RangeDataSeries _lowerBackground = new("LowerBackground", Strings.LowerFill)
    {
        RangeColor = _lowerFillDefaultColor,
        DrawAbovePrice = false,
        Visible = false
    };

    private readonly RangeDataSeries _lowerBackgroundRes = new("LowerBackgroundRes", "Lower Fill res")
    {
        RangeColor = _lowerFillDefaultColor,
        DrawAbovePrice = false,
        Visible = false,
        IsHidden = true
    };

    private readonly RangeDataSeries _midDownBackground = new("MidDownBackground", Strings.MiddleFillDown)
    {
        RangeColor = _middleFillDefaultColor,
        DrawAbovePrice = false,
        Visible = false
    };

    private readonly RangeDataSeries _midDownBackgroundRes = new("MidDownBackgroundRes", "Middle Fill Down res")
    {
        RangeColor = _middleFillDefaultColor,
        DrawAbovePrice = false,
        Visible = false,
        IsHidden = true
    };

    private readonly RangeDataSeries _midUpBackground = new("MidUpBackground", Strings.MiddleFillUp)
    {
        RangeColor = _middleFillDefaultColor,
        DrawAbovePrice = false,
        Visible = false,
    };

    private readonly RangeDataSeries _midUpBackgroundRes = new("MidUpBackgroundRes", "Middle Fill Up Res")
    {
        RangeColor = _middleFillDefaultColor,
        DrawAbovePrice = false,
        Visible = false,
        IsHidden = true
    };

    private readonly RangeDataSeries _upper2Background = new("Upper2Background", Strings.UpperFill2)
    {
        RangeColor = _upperFillDefaultColor,
        DrawAbovePrice = false,
        Visible = false
    };

    private readonly RangeDataSeries _upper2BackgroundRes = new("Upper2BackgroundRes", "Upper Fill 2 res")
    {
        RangeColor = _upperFillDefaultColor,
        DrawAbovePrice = false,
        Visible = false,
        IsHidden = true
    };

    private readonly RangeDataSeries _upperBackground = new("UpperBackground", Strings.UpperFill)
    {
        RangeColor = _upperFillDefaultColor,
        DrawAbovePrice = false,
        Visible = false
    };

    private readonly RangeDataSeries _upperBackgroundRes = new("UpperBackgroundRes", "Upper Fill res")
    {
        RangeColor = _upperFillDefaultColor,
        DrawAbovePrice = false,
        Visible = false,
        IsHidden = true
    };

    private readonly ValueDataSeries _prevNegValueSeries = new("PrevNegValueSeries", "Previous lower value")
    {
        Color = GetColorFromHex("#FFCD5C5C"),
        VisualType = VisualMode.Cross,
        ShowZeroValue = false,
        Width = 5
    };

    private readonly ValueDataSeries _prevPosValueSeries = new("PrevPosValueSeries", "Previous upper value")
    {
        Color = GetColorFromHex("#FF4CAF50"),
        VisualType = VisualMode.Cross,
        ShowZeroValue = false,
        Width = 5
    };

    // Custom period only: the VWAP of the last bar inside the window, carried over the bars outside it.
    private readonly ValueDataSeries _lastInsideValue = new("lastInsideValue");
    private readonly ValueDataSeries _sumSrcSrcVol = new("sumSrcSrcVol");
    private readonly ValueDataSeries _totalVolToClose = new("volToClose");
    private readonly ValueDataSeries _totalVolume = new("totalVolume");
    private readonly ValueDataSeries _vwapTwap = new("VwapTwap", "VWAP|TWAP")
    {
        Width = 3,
        Color = GetColorFromHex("#FFFF5252"),
        DescriptionKey = nameof(Strings.BaseLineSettingsDescription)
    };

    private bool _allowCustomStartPoint;
    private bool _calcStarted;
    private int _days;
    private bool _isReserved;

    private VWAPPeriodType _periodType = VWAPPeriodType.Daily;
    private bool _showFirstPeriod;
    private decimal _stdev = 1;
    private decimal _stdev1 = 2;
    private decimal _stdev2 = 3;
    private int _targetBar;
    private VWAPMode _twapMode = VWAPMode.VWAP;
#pragma warning disable CS0649
    private bool _userCalculation;
#pragma warning restore CS0649
    private int _zeroBar;
    private VolumeType _volumeMode = VolumeType.Total;
    private System.Drawing.Color _bullishColor = GetColorFromHex("#FF2196F3").Convert();
    private System.Drawing.Color _bearishColor = GetColorFromHex("#FFB22222").Convert();
    private bool _coloredDirection = true;
    private bool _vWAPOnly = true;
    private FilterTimeSpan _customSessionStartFilter;
    private FilterTimeSpan _customSessionEndFilter;
    private FilterEnum<SessionTimeAnchors> _timeAnchorFilter;

    #endregion

    #region Properties

    [Browsable(false)]
    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.AllowCustomStartPoint), GroupName = nameof(Strings.CustomVWAP), Description = nameof(Strings.AllowCustomStartPointDescription), Order = 1001)]
    public bool AllowCustomStartPoint
    {
        get => _allowCustomStartPoint;
        set
        {
            _allowCustomStartPoint = value;
            StartKeyFilter.Enabled = DeleteKeyFilter.Enabled = SavePointFilter.Enabled = ResetOnSessionFilter.Enabled = value;

            if (!_allowCustomStartPoint)
                StartBar = _targetBar = 0;

            RecalculateValues();
        }
    }

    [Browsable(false)]
    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.SetStartPoint), GroupName = nameof(Strings.CustomVWAP), Description = nameof(Strings.SetStartPointKeyFilterDescription), Order = 1010)]
    public FilterKey StartKeyFilter { get; set; } = new(false) { Value = CrossKey.F };

    [Browsable(false)]
    public CrossKey StartKey
    {
        get => StartKeyFilter.Value;
        set => StartKeyFilter.Value = value;
    }

    [Browsable(false)]
    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.DeleteStartPoint), GroupName = nameof(Strings.CustomVWAP), Description = nameof(Strings.DeleteStartPointKeyFilterDescription), Order = 1020)]
    public FilterKey DeleteKeyFilter { get; set; } = new(false) { Value = CrossKey.G };

    [Browsable(false)]
    public CrossKey DeleteKey
    {
        get => DeleteKeyFilter.Value;
        set => DeleteKeyFilter.Value = value;
    }

    [Browsable(false)]
    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.SaveStartPoint), GroupName = nameof(Strings.CustomVWAP), Description = nameof(Strings.SaveCustomStartingPointDescription), Order = 1030)]
    public FilterBool SavePointFilter { get; set; } = new(false);

    [Browsable(false)]
    public bool SavePoint
    {
        get => SavePointFilter.Value;
        set => SavePointFilter.Value = value;
    }

    [Browsable(false)]
    public DateTime StartDate { get; set; }

    [Browsable(false)]
    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.ResetOnSession), GroupName = nameof(Strings.CustomVWAP), Description = nameof(Strings.ResetOnSessionFilterDescription), Order = 1040)]
    public FilterBool ResetOnSessionFilter { get; set; } = new(false);

    [Browsable(false)]
    public bool ResetOnSession
    {
        get => ResetOnSessionFilter.Value;
        set => ResetOnSessionFilter.Value = value;
    }

    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.ColoredDirection), GroupName = nameof(Strings.Visualization), Description = nameof(Strings.ColoredDirectionDescription), Order = 200)]
    [Tab(TabName = nameof(Strings.Visualization), TabOrder = 1, ResourceType = typeof(Strings))]
    public bool ColoredDirection
    {
        get => _coloredDirection;
        set
        {
            _coloredDirection = value;

            RecalculateValues();
        }
    }

    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.BullishColor), GroupName = nameof(Strings.Visualization), Description = nameof(Strings.BullishColorDescription), Order = 210)]
    [Tab(TabName = nameof(Strings.Visualization), TabOrder = 1, ResourceType = typeof(Strings))]
    public CrossColor BullishColor
    {
        get => _bullishColor.Convert();
        set
        {
            _bullishColor = value.Convert();
            RecalculateValues();
        }
    }

    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.BearlishColor), GroupName = nameof(Strings.Visualization), Description = nameof(Strings.BearishColorDescription), Order = 220)]
    [Tab(TabName = nameof(Strings.Visualization), TabOrder = 1, ResourceType = typeof(Strings))]
    public CrossColor BearishColor
    {
        get => _bearishColor.Convert();
        set
        {
            _bearishColor = value.Convert();
            RecalculateValues();
        }
    }

    [Browsable(false)]
    public int StartBar { get; set; }

    [Parameter]
    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Period), GroupName = nameof(Strings.Settings), Description = nameof(Strings.PeriodTypeDescription), Order = 10)]
    [Tab(TabName = nameof(Strings.Data), TabOrder = 0, ResourceType = typeof(Strings))]
    public VWAPPeriodType Type
    {
        get => _periodType;
        set
        {
            _periodType = value;
            CustomSessionStartFilter.Enabled = CustomSessionEndFilter.Enabled = TimeAnchorFilter.Enabled = value == VWAPPeriodType.Custom;
            RecalculateValues();
        }
    }

    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Mode), GroupName = nameof(Strings.Settings), Description = nameof(Strings.CalculationModeDescription), Order = 20)]
    [Tab(TabName = nameof(Strings.Data), TabOrder = 0, ResourceType = typeof(Strings))]
    public VWAPMode TWAPMode
    {
        get => _twapMode;
        set
        {
            _twapMode = value;
            RecalculateValues();
        }
    }

    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.VolumeType), GroupName = nameof(Strings.Settings), Description = nameof(Strings.VolumeTypeDescription), Order = 25)]
    [Tab(TabName = nameof(Strings.Data), TabOrder = 0, ResourceType = typeof(Strings))]
    public VolumeType VolumeMode
    {
        get => _volumeMode;
        set
        {
            _volumeMode = value;
            RecalculateValues();
        }
    }

    [Browsable(false)]
    [Obsolete]
    public int Period { get; set; } = 300;

    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.FirstDev), GroupName = nameof(Strings.Settings), Description = nameof(Strings.StdDevPeriodDescription), Order = 40)]
    [Tab(TabName = nameof(Strings.Data), TabOrder = 0, ResourceType = typeof(Strings))]
    [Range(0.0000001, 10000)]
    public decimal StDev
    {
        get => _stdev;
        set
        {
            _stdev = value;
            RecalculateValues();
        }
    }

    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.SecondDev), GroupName = nameof(Strings.Settings), Description = nameof(Strings.StdDevPeriodDescription), Order = 50)]
    [Tab(TabName = nameof(Strings.Data), TabOrder = 0, ResourceType = typeof(Strings))]
    [Range(0.0000001, 10000)]
    public decimal StDev1
    {
        get => _stdev1;
        set
        {
            _stdev1 = value;
            RecalculateValues();
        }
    }

    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.ThirdDev), GroupName = nameof(Strings.Settings), Description = nameof(Strings.StdDevPeriodDescription), Order = 60)]
    [Tab(TabName = nameof(Strings.Data), TabOrder = 0, ResourceType = typeof(Strings))]
    [Range(0.0000001, 10000)]
    public decimal StDev2
    {
        get => _stdev2;
        set
        {
            _stdev2 = value;
            RecalculateValues();
        }
    }

    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.SessionBegin), GroupName = nameof(Strings.Settings), Description = nameof(Strings.SessionBeginDescription), Order = 70)]
    [Tab(TabName = nameof(Strings.Data), TabOrder = 0, ResourceType = typeof(Strings))]
    public FilterTimeSpan CustomSessionStartFilter
    {
        get => _customSessionStartFilter;
        set => SetTrackedProperty(ref _customSessionStartFilter, value, propName =>
        {
            if (propName == nameof(FilterTimeSpan.Value))
                RecalculateValues();
        });
    }

    [Browsable(false)]
    public TimeSpan CustomSessionStart
    {
        get => _customSessionStartFilter.Value;
        set => _customSessionStartFilter.Value = value;
    }

    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.SessionEnd), GroupName = nameof(Strings.Settings), Description = nameof(Strings.SessionEndDescription), Order = 80)]
    [Tab(TabName = nameof(Strings.Data), TabOrder = 0, ResourceType = typeof(Strings))]
    public FilterTimeSpan CustomSessionEndFilter
    {
        get => _customSessionEndFilter;
        set => SetTrackedProperty(ref _customSessionEndFilter, value, propName =>
        {
            if (propName == nameof(FilterTimeSpan.Value))
                RecalculateValues();
        });
    }

    [Browsable(false)]
    public TimeSpan CustomSessionEnd
    {
        get => _customSessionEndFilter.Value;
        set => _customSessionEndFilter.Value = value;
    }

    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.SessionTimeAnchor), GroupName = nameof(Strings.Settings), Description = nameof(Strings.SessionTimeAnchorDescription), Order = 85)]
    [Tab(TabName = nameof(Strings.Data), TabOrder = 0, ResourceType = typeof(Strings))]
    public FilterEnum<SessionTimeAnchors> TimeAnchorFilter
    {
        get => _timeAnchorFilter;
        set => SetTrackedProperty(ref _timeAnchorFilter, value, propName =>
        {
            if (propName == nameof(FilterEnum<SessionTimeAnchors>.Value))
                RecalculateValues();
        });
    }

    SessionTimeAnchors? ISessionTimeAnchorIndicator.TimeAnchor => _timeAnchorFilter is { Enabled: true } filter ? filter.Value : null;

    [Display(ResourceType = typeof(Strings), GroupName = nameof(Strings.Calculation), Name = nameof(Strings.DaysLookBack), Order = int.MaxValue, Description = nameof(Strings.DaysLookBackDescription))]
    [Tab(TabName = nameof(Strings.Data), TabOrder = 0, ResourceType = typeof(Strings))]
    [Range(0, 1000)]
    public int Days
    {
        get => _days;
        set
        {
            _days = value;
            RecalculateValues();
        }
    }

    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.ShowFirstPartialPeriod), GroupName = nameof(Strings.Settings), Description = nameof(Strings.ShowFirstPeriodDescription), Order = 90)]
    [Tab(TabName = nameof(Strings.Data), TabOrder = 0, ResourceType = typeof(Strings))]
    public bool ShowFirstPeriod
    {
        get => _showFirstPeriod;
        set
        {
            _showFirstPeriod = value;
            RecalculateValues();
        }
    }

    [Display(ResourceType = typeof(Strings), Name = nameof(Strings.VWAPOnly), GroupName = nameof(Strings.Settings), Description = nameof(Strings.ShowBaseElementOnlyDescription), Order = 100)]
    [Tab(TabName = nameof(Strings.Data), TabOrder = 0, ResourceType = typeof(Strings))]
    public bool VWAPOnly
    {
        get => _vWAPOnly;
        set
        {
            _vWAPOnly = value;
            SetVWAPOnly(_vWAPOnly);
        }
    }

    #endregion

    #region ctor

    BidAskVolumeUsage IBidAskVolumeDependent.BidAskVolumeUsage => TWAPMode == VWAPMode.VWAP && VolumeMode is VolumeType.Bid or VolumeType.Ask ? BidAskVolumeUsage.Full : BidAskVolumeUsage.None;

    public VWAP()
        : base(DataSeriesType.HLC3)
    {
        _days = 20;

        DataSeries[0] = _vwapTwap;

        DataSeries.Add(_lower2);
        DataSeries.Add(_upper2);
        DataSeries.Add(_lower1);
        DataSeries.Add(_upper1);
        DataSeries.Add(_lower);
        DataSeries.Add(_upper);
        DataSeries.Add(_prevPosValueSeries);
        DataSeries.Add(_prevNegValueSeries);

        _upper2Background.PropertyChanged += Upper2Changed;
        DataSeries.Add(_upper2Background);
        DataSeries.Add(_upper2BackgroundRes);

        _upperBackground.PropertyChanged += UpperChanged;
        DataSeries.Add(_upperBackground);
        DataSeries.Add(_upperBackgroundRes);

        _midUpBackground.PropertyChanged += MidUpChanged;
        DataSeries.Add(_midUpBackground);
        DataSeries.Add(_midUpBackgroundRes);

        _midDownBackground.PropertyChanged += MidDownChanged;
        DataSeries.Add(_midDownBackground);
        DataSeries.Add(_midDownBackgroundRes);

        _lowerBackground.PropertyChanged += LowerChanged;
        DataSeries.Add(_lowerBackground);
        DataSeries.Add(_lowerBackgroundRes);

        _lower2Background.PropertyChanged += Lower2Changed;
        DataSeries.Add(_lower2Background);
        DataSeries.Add(_lower2BackgroundRes);

        CustomSessionStartFilter = new FilterTimeSpan(false);
        CustomSessionEndFilter = new FilterTimeSpan(false) { Value = new TimeSpan(23, 59, 59) };
        // PLAT-907: a new indicator anchors its session to the exchange time (product, 17.12.2026); OnDeserializing keeps the chart time of settings saved without the anchor.
        TimeAnchorFilter = new FilterEnum<SessionTimeAnchors>(false) { Value = SessionTimeAnchors.ExchangeTime };
        CustomSessionStartFilter.Enabled = CustomSessionEndFilter.Enabled = TimeAnchorFilter.Enabled = _periodType == VWAPPeriodType.Custom;

        ResetOnSessionFilter.PropertyChanged += ResetOnSessionFilter_PropertyChanged;
    }

    private void ResetOnSessionFilter_PropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == "Value")
            RecalculateValues();
    }

    #endregion

    #region Protected methods

    protected override void OnInitialize()
    {
        _prevNegValueSeries.ShowZeroValue = false;
        _prevPosValueSeries.ShowZeroValue = false;
    }

    protected override void OnRecalculate()
    {
        _upper2BackgroundRes.Visible = _upper2Background.Visible;
        _upper2BackgroundRes.DrawAbovePrice = _upper2Background.DrawAbovePrice;

        _upperBackgroundRes.Visible = _upperBackground.Visible;
        _upperBackgroundRes.DrawAbovePrice = _upperBackground.DrawAbovePrice;

        _midUpBackgroundRes.Visible = _midUpBackground.Visible;
        _midUpBackgroundRes.DrawAbovePrice = _midUpBackground.DrawAbovePrice;

        _midDownBackgroundRes.Visible = _midDownBackground.Visible;
        _midDownBackgroundRes.DrawAbovePrice = _midDownBackground.DrawAbovePrice;

        _lowerBackgroundRes.Visible = _lowerBackground.Visible;
        _lowerBackgroundRes.DrawAbovePrice = _lowerBackground.DrawAbovePrice;

        _lower2BackgroundRes.Visible = _lower2Background.Visible;
        _lower2BackgroundRes.DrawAbovePrice = _lower2Background.DrawAbovePrice;
    }

    protected override void OnCalculate(int bar, decimal value)
    {
        if (bar == 0)
        {
            _calcStarted = false;

            if (SavePointFilter.Enabled && SavePointFilter.Value)
                _targetBar = BarFromDate(StartDate);

            DataSeries.ForEach(x => x.Clear());
            _totalVolToClose.Clear();
            _totalVolume.Clear();
            _lastInsideValue.Clear();

            if (_userCalculation && SavePointFilter.Enabled && SavePointFilter.Value)
            {
                if (_targetBar > 0)
                {
                    DataSeries.ForEach(x =>
                    {
                        if (x is ValueDataSeries series)
                            series.SetPointOfEndLine(_targetBar - 1);
                    });
                }
            }
            else
            {
                _targetBar = 0;

                if (_days > 0)
                {
                    var days = 0;

                    for (var i = CurrentBar - 1; i >= 0; i--)
                    {
                        _targetBar = i;

                        if (!IsNewSession(i))
                            continue;

                        days++;

                        if (days == _days)
                            break;
                    }

                    if (_targetBar > 0)
                    {
                        DataSeries.ForEach(x =>
                        {
                            if (x is ValueDataSeries series)
                                series.SetPointOfEndLine(_targetBar - 1);
                        });
                    }
                }
            }
        }

        if (bar < _targetBar)
            return;

        if (Type is VWAPPeriodType.Custom && !InsideSession(bar))
        {
            _lastInsideValue[bar] = bar > _targetBar ? _lastInsideValue[bar - 1] : 0;

            DataSeries.ForEach(x =>
            {
                if (x is ValueDataSeries series)
                    series.SetPointOfEndLine(bar - 1);
            });
            return;
        }

        if (!ShowFirstPeriod && !AllowCustomStartPoint && !_calcStarted
            && Type is VWAPPeriodType.Weekly or VWAPPeriodType.Monthly or VWAPPeriodType.Custom)
        {
            if (bar == 0 && Type is not VWAPPeriodType.Custom)
                return;

            switch (Type)
            {
                case VWAPPeriodType.Weekly:
                    _calcStarted = IsNewWeek(bar);
                    break;
                case VWAPPeriodType.Monthly:
                    _calcStarted = IsNewMonth(bar);
                    break;
                case VWAPPeriodType.Custom:
                    _calcStarted = IsNewCustomSession(bar);
                    break;
            }

            if (!_calcStarted)
                return;
        }

        var needReset = false;
        var candle = GetCandle(bar);

        var volume = VolumeMode switch
        {
            VolumeType.Total => candle.Volume,
            VolumeType.Bid => candle.Bid,
            VolumeType.Ask => candle.Ask,
            _ => candle.Volume
        };

        var typical = value;

        if (bar == _targetBar)
        {
            _zeroBar = bar;
            _totalVolume[bar] = volume;
            _sumSrcSrcVol[bar] = volume * typical * typical;

            if (_twapMode == VWAPMode.TWAP)
                _vwapTwap[bar] = _totalVolToClose[bar] = _upper[bar] = _lower[bar] = _upper1[bar] = _lower1[bar] = _upper2[bar] = _lower2[bar] = typical;
            else
            {
                _totalVolToClose[bar] = typical * volume;

                _vwapTwap[bar] = _upper[bar] =
                    _lower[bar] = _upper1[bar] = _lower1[bar] = _upper2[bar] = _lower2[bar] = volume == 0 ? 0 : typical;
            }

            _lastInsideValue[bar] = _vwapTwap[bar];

            return;
        }

        var prevCandle = GetCandle(bar - 1);

        switch (Type)
        {
            case VWAPPeriodType.M15 when PeriodNumber(prevCandle.Time, TimeSpan.FromMinutes(15)) != PeriodNumber(candle.Time, TimeSpan.FromMinutes(15)):
            case VWAPPeriodType.M30 when PeriodNumber(prevCandle.Time, TimeSpan.FromMinutes(30)) != PeriodNumber(candle.Time, TimeSpan.FromMinutes(30)):
            case VWAPPeriodType.Hourly when prevCandle.Time.Hour != candle.Time.Hour:
            // H4 periods follow the chart's H4 candles: counted from the session start, not from midnight UTC.
            case VWAPPeriodType.H4 when DataProvider!.GetCustomStartTime(prevCandle.Time, TimeSpan.FromHours(4)) != DataProvider.GetCustomStartTime(candle.Time, TimeSpan.FromHours(4)):
            case VWAPPeriodType.Daily when IsNewSession(bar):
            case VWAPPeriodType.Weekly when IsNewWeek(bar):
            case VWAPPeriodType.Monthly when IsNewMonth(bar):
            case VWAPPeriodType.Custom when IsNewCustomSession(bar):
                needReset = true;
                break;
        }

        var setStartOfLine = needReset;

        if (setStartOfLine && Type == VWAPPeriodType.Daily && ChartInfo.TimeFrame == "Daily")
            setStartOfLine = false;

        if (needReset && ((AllowCustomStartPoint && ResetOnSessionFilter.Enabled && ResetOnSessionFilter.Value) || !AllowCustomStartPoint))
        {
            _zeroBar = bar;
            _totalVolume[bar] = volume;
            _totalVolToClose[bar] = _twapMode == VWAPMode.TWAP ? typical : typical * volume;
            _sumSrcSrcVol[bar] = volume * typical * typical;

            if (setStartOfLine)
            {
                if (!_upper1.IsThisPointOfStartBar(bar - 1))
                    _isReserved = !_isReserved;

                ((ValueDataSeries)DataSeries[0]).SetPointOfEndLine(bar - 1);
                _upper.SetPointOfEndLine(bar - 1);
                _lower.SetPointOfEndLine(bar - 1);
                _upper1.SetPointOfEndLine(bar - 1);
                _lower1.SetPointOfEndLine(bar - 1);
                _upper2.SetPointOfEndLine(bar - 1);
                _lower2.SetPointOfEndLine(bar - 1);
            }
        }
        else
        {
            _totalVolume[bar] = _totalVolume[bar - 1] + volume;
            _totalVolToClose[bar] = _totalVolToClose[bar - 1] + (_twapMode == VWAPMode.TWAP ? typical : typical * volume);

            if (_twapMode is VWAPMode.VWAP)
            {
                var barVariance = volume * typical * typical;
                _sumSrcSrcVol[bar] = _sumSrcSrcVol[bar - 1] + barVariance;
            }
        }

        decimal stdDev = 0m, currentValue, lastValue;

        if (_twapMode == VWAPMode.TWAP)
        {
            _vwapTwap[bar] = _totalVolToClose[bar] / (bar - _zeroBar + 1);
            currentValue = _vwapTwap[bar];
            lastValue = _vwapTwap[bar - 1];

            if (bar != _zeroBar)
            {
#pragma warning disable CS0612
                var period = Math.Min(bar - _zeroBar, Period);
#pragma warning restore CS0612
                var average = _vwapTwap.CalcAverage(period, bar);
                var sqrSum = 0m;

                for (var i = bar - period; i <= bar; i++)
                {
                    var diff = average - _vwapTwap[i];
                    sqrSum += diff * diff;
                }

                stdDev = (decimal)Math.Sqrt((double)sqrSum / period);
            }
        }
        else
        {
            // Replay can open a period before any volume has arrived.
            var totalVolume = _totalVolume[bar];
            _vwapTwap[bar] = totalVolume == 0 ? 0 : _totalVolToClose[bar] / totalVolume;
            currentValue = _vwapTwap[bar];
            lastValue = _vwapTwap[bar - 1];

            var variance = totalVolume == 0 ? 0 : _sumSrcSrcVol[bar] / totalVolume - currentValue * currentValue;
            variance = variance < 0 ? 0 : variance;
            stdDev = (decimal)Math.Sqrt((double)variance);
        }

        if (bar - _zeroBar > 1) //temp solution, colored series point bug
        {
            if (ColoredDirection && bar != 0)
            {
                _vwapTwap.Colors[bar] = _vwapTwap[bar] > _vwapTwap[bar - 1]
                    ? _bullishColor
                    : _bearishColor;
            }
        }

        var std = stdDev * _stdev;
        var std1 = stdDev * _stdev1;
        var std2 = stdDev * _stdev2;

        _upper[bar] = currentValue + std;
        _lower[bar] = currentValue - std;
        _upper1[bar] = currentValue + std1;
        _lower1[bar] = currentValue - std1;
        _upper2[bar] = currentValue + std2;
        _lower2[bar] = currentValue - std2;

        SetBackgroundValues(bar, currentValue);
        _lastInsideValue[bar] = currentValue;

        if (bar == 0)
            return;

        _prevPosValueSeries[bar] = 0m;
        _prevNegValueSeries[bar] = 0m;

        if (needReset)
        {
            // Bars outside the custom window keep a zero value, so the previous period ended on its last bar inside the window.
            if (Type is VWAPPeriodType.Custom)
                lastValue = _lastInsideValue[bar - 1];

            if (lastValue < currentValue)
                _prevPosValueSeries[bar] = lastValue;
            else
                _prevNegValueSeries[bar] = lastValue;
        }
        else
        {
            var prevValue = _prevPosValueSeries[bar - 1] != 0
                ? _prevPosValueSeries[bar - 1]
                : _prevNegValueSeries[bar - 1];

            if (candle.Close >= prevValue)
                _prevPosValueSeries[bar] = prevValue;
            else
                _prevNegValueSeries[bar] = prevValue;
        }

        if (_prevNegValueSeries[bar] is 0)
            _prevNegValueSeries.SetPointOfEndLine(bar);

        if (_prevPosValueSeries[bar] is 0)
            _prevPosValueSeries.SetPointOfEndLine(bar);
    }

    #endregion

    #region Private methods

    // PLAT-907: settings saved by older builds have no anchor and were made in the chart time.
    [OnDeserializing]
    private void OnDeserializing(StreamingContext context)
    {
        _timeAnchorFilter?.SetValueSilently(SessionTimeAnchors.ChartTime);
    }

    private static long PeriodNumber(DateTime time, TimeSpan period) => time.Ticks / period.Ticks;

    private void SetVWAPOnly(bool toHideAll)
    {
        _upperBackground.Visible = !toHideAll;
        _lowerBackground.Visible = !toHideAll;
        _upper2Background.Visible = !toHideAll;
        _lower2Background.Visible = !toHideAll;
        _midUpBackground.Visible = !toHideAll;
        _midDownBackground.Visible = !toHideAll;

        if (toHideAll)
        {
            _upper.VisualType = VisualMode.Hide;
            _upper1.VisualType = VisualMode.Hide;
            _upper2.VisualType = VisualMode.Hide;
            _lower.VisualType = VisualMode.Hide;
            _lower1.VisualType = VisualMode.Hide;
            _lower2.VisualType = VisualMode.Hide;
        }
        else
        {
            _upper.VisualType = VisualMode.Line;
            _upper1.VisualType = VisualMode.Line;
            _upper2.VisualType = VisualMode.Line;
            _lower.VisualType = VisualMode.Line;
            _lower1.VisualType = VisualMode.Line;
            _lower2.VisualType = VisualMode.Line;
        }
    }

    private void SetBackgroundValues(int bar, decimal value)
    {
        if (_isReserved)
        {
            SetBackgroundRange(_upper2BackgroundRes, bar, _upper2[bar], _upper1[bar]);
            SetBackgroundRange(_upperBackgroundRes, bar, _upper1[bar], _upper[bar]);
            SetBackgroundRange(_midUpBackgroundRes, bar, _upper[bar], value);
            SetBackgroundRange(_midDownBackgroundRes, bar, value, _lower[bar]);
            SetBackgroundRange(_lowerBackgroundRes, bar, _lower[bar], _lower1[bar]);
            SetBackgroundRange(_lower2BackgroundRes, bar, _lower1[bar], _lower2[bar]);
        }
        else
        {
            SetBackgroundRange(_upper2Background, bar, _upper2[bar], _upper1[bar]);
            SetBackgroundRange(_upperBackground, bar, _upper1[bar], _upper[bar]);
            SetBackgroundRange(_midUpBackground, bar, _upper[bar], value);
            SetBackgroundRange(_midDownBackground, bar, value, _lower[bar]);
            SetBackgroundRange(_lowerBackground, bar, _lower[bar], _lower1[bar]);
            SetBackgroundRange(_lower2Background, bar, _lower1[bar], _lower2[bar]);
        }
    }

    private void Lower2Changed(object sender, PropertyChangedEventArgs e)
    {
        var value = _lower2Background.GetType().GetProperty(e.PropertyName)?.GetValue(_lower2Background, null);
        _lower2BackgroundRes.GetType().GetProperty(e.PropertyName)?.SetValue(_lower2BackgroundRes, value);
    }

    private void LowerChanged(object sender, PropertyChangedEventArgs e)
    {
        var value = _lowerBackground.GetType().GetProperty(e.PropertyName)?.GetValue(_lowerBackground, null);
        _lowerBackgroundRes.GetType().GetProperty(e.PropertyName)?.SetValue(_lowerBackgroundRes, value);
    }

    private void MidDownChanged(object sender, PropertyChangedEventArgs e)
    {
        var value = _midDownBackground.GetType().GetProperty(e.PropertyName)?.GetValue(_midDownBackground, null);
        _midDownBackgroundRes.GetType().GetProperty(e.PropertyName)?.SetValue(_midDownBackgroundRes, value);
    }

    private void MidUpChanged(object sender, PropertyChangedEventArgs e)
    {
        var value = _midUpBackground.GetType().GetProperty(e.PropertyName)?.GetValue(_midUpBackground, null);
        _midUpBackgroundRes.GetType().GetProperty(e.PropertyName)?.SetValue(_midUpBackgroundRes, value);
    }

    private void UpperChanged(object sender, PropertyChangedEventArgs e)
    {
        var value = _upperBackground.GetType().GetProperty(e.PropertyName)?.GetValue(_upperBackground, null);
        _upperBackgroundRes.GetType().GetProperty(e.PropertyName)?.SetValue(_upperBackgroundRes, value);
    }

    private void Upper2Changed(object sender, PropertyChangedEventArgs e)
    {
        var value = _upper2Background.GetType().GetProperty(e.PropertyName)?.GetValue(_upper2Background, null);
        _upper2BackgroundRes.GetType().GetProperty(e.PropertyName)?.SetValue(_upper2BackgroundRes, value);
    }

    private int BarFromDate(DateTime date)
    {
        var bar = CurrentBar - 1;

        for (var i = CurrentBar - 1; i >= 0; i--)
        {
            var candle = GetCandle(i);
            bar = i;

            if (candle.Time <= date && candle.LastTime >= date)
                break;
        }

        return bar;
    }

    private bool IsNewCustomSession(int bar)
    {
        var currentBar = GetCandle(bar);
        var anchor = TimeAnchorFilter.Value;

        DateTime? prevEndTime = bar > 0 ? InstrumentInfo.GetAnchoredTime(GetCandle(bar - 1).LastTime, anchor) : null;
        var startTime = InstrumentInfo.GetAnchoredTime(currentBar.Time, anchor);
        var endTime = InstrumentInfo.GetAnchoredTime(currentBar.LastTime, anchor);

        return CustomSessionExtensions.IsSessionStartCrossed(prevEndTime, startTime, endTime, _customSessionStartFilter.Value);
    }

    private bool InsideSession(int bar)
    {
        var currentBar = GetCandle(bar);

        var startTime = InstrumentInfo.GetAnchoredTime(currentBar.Time, TimeAnchorFilter.Value);
        var endTime = InstrumentInfo.GetAnchoredTime(currentBar.LastTime, TimeAnchorFilter.Value);

        var customSessionStart = _customSessionStartFilter.Value;
        var customSessionEnd = _customSessionEndFilter.Value;
        var sessionCrossesMidnight = customSessionStart > customSessionEnd;

        bool isInSession;
        if (sessionCrossesMidnight)
        {
            isInSession = (startTime.TimeOfDay >= customSessionStart || startTime.TimeOfDay <= customSessionEnd) ||
                (endTime.TimeOfDay >= customSessionStart || endTime.TimeOfDay <= customSessionEnd) ||
                (startTime.TimeOfDay <= customSessionEnd && endTime.TimeOfDay >= customSessionStart);
        }
        else
        {
            isInSession = (startTime.TimeOfDay >= customSessionStart && startTime.TimeOfDay <= customSessionEnd) ||
                (endTime.TimeOfDay >= customSessionStart && endTime.TimeOfDay <= customSessionEnd) ||
                (startTime.TimeOfDay <= customSessionEnd && endTime.TimeOfDay >= customSessionStart);
        }

        return isInSession;
    }

    #endregion

    #region Private static methods

    private static void SetBackgroundRange(RangeDataSeries series, int bar, decimal upper, decimal lower)
    {
        var range = series[bar] ??= new RangeValue();
        range.Upper = upper;
        range.Lower = lower;
    }

    private static CrossColor GetColorFromHex(string hexString)
    {
        return (CrossColor)TypeDescriptor.GetConverter(typeof(CrossColor)).ConvertFromString(hexString);
    }

    #endregion
}
