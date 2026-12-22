namespace ATAS.Indicators.Technical;

using System;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Runtime.Serialization;

using ATAS.Indicators.Drawing;

using OFT.Attributes;
using OFT.Localization;

[Category(IndicatorCategories.VolumeOrderFlow)]
[DisplayName("Bar's Volume Filter")]
[Display(ResourceType = typeof(Strings), Description = nameof(Strings.BarVolumeFilterDescription))]
[HelpLink("https://help.atas.net/support/solutions/articles/72000602326")]
public class BarVolumeFilter : Indicator, IBidAskVolumeDependent, ISessionTimeAnchorIndicator
{
	#region Nested types

	public enum VolumeType
	{
		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.Volume))]
		Volume,

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.Ticks))]
		Ticks,

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.Delta))]
		Delta,

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.Bid))]
		Bid,

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.Ask))]
		Ask
	}

	#endregion

	#region Fields
	
	private readonly PaintbarsDataSeries _paintBars = new("PaintBars", "Paint bars");
	private CrossColor _color = DefaultColors.Orange.Convert();
	private TimeSpan _endTime;
	private TimeSpan _startTime;
	private int _targetBar;
	private bool _timeFilterEnabled;
	// PLAT-907: a new indicator anchors its session to the exchange time (product, 17.12.2026); OnDeserializing keeps the chart time of settings saved without the anchor.
	private SessionTimeAnchors _timeAnchor = SessionTimeAnchors.ExchangeTime;
	private VolumeType _volumeType;

    #endregion

    #region Properties

	[Display(ResourceType = typeof(Strings), GroupName = nameof(Strings.Settings), Name = nameof(Strings.Type), Description = nameof(Strings.VolumeTypeDescription), Order = 5)]
	public VolumeType Type
	{
		get => _volumeType;
		set
		{
			_volumeType = value;
			RecalculateValues();
		}
	}

	[Browsable(false)]
	public decimal MinFilter
	{
		get => MinimumFilter.Value;
		set
		{
			MinimumFilter.Value = value;
			RecalculateValues();
		}
	}

	[Display(ResourceType = typeof(Strings), GroupName = nameof(Strings.Settings), Name = nameof(Strings.Minimum), Description = nameof(Strings.MinimumFilterDescription), Order = 10)]
	// PLAT-5080: the thresholds may be set in money (not for ticks); they are compared at the bar's close
	public VolumeFilter MinimumFilter { get; set; } = new()
		{ Value = 0, Enabled = false };

	[Display(ResourceType = typeof(Strings), GroupName = nameof(Strings.Settings), Name = nameof(Strings.Maximum), Description = nameof(Strings.MaximumFilterDescription), Order = 20)]
	public VolumeFilter MaximumFilter { get; set; } = new()
		{ Value = 100 };

	[Browsable(false)]
	public decimal MaxFilter
	{
		get => MaximumFilter.Value;
		set
		{
			MaximumFilter.Value = value;
			RecalculateValues();
		}
	}

	[Display(ResourceType = typeof(Strings), GroupName = nameof(Strings.Settings), Name = nameof(Strings.Color), Description = nameof(Strings.FilterCandleColorDescription), Order = 40)]
	public CrossColor FilterColor
	{
		get => _color;
		set
		{
			_color = value;
			RecalculateValues();
		}
	}

	[Display(ResourceType = typeof(Strings), GroupName = nameof(Strings.TimeFilter), Name = nameof(Strings.Enabled), Description = nameof(Strings.UseTimeFilterDescription), Order = 100)]
	public bool TimeFilterEnabled
	{
		get => _timeFilterEnabled;
		set
		{
			_timeFilterEnabled = value;
			RecalculateValues();
			RaisePropertyChanged(nameof(TimeFilterEnabled));
		}
	}

	[Display(ResourceType = typeof(Strings), GroupName = nameof(Strings.TimeFilter), Name = nameof(Strings.StartTime), Description = nameof(Strings.StartTimeFilterDescription), Order = 110)]
	[EnabledWhen(nameof(TimeFilterEnabled), true)]
	public TimeSpan StartTime
	{
		get => _startTime;
		set
		{
			_startTime = value;
			RecalculateValues();
		}
	}

	[Display(ResourceType = typeof(Strings), GroupName = nameof(Strings.TimeFilter), Name = nameof(Strings.EndTime), Description = nameof(Strings.EndTimeFilterDescription), Order = 120)]
	[EnabledWhen(nameof(TimeFilterEnabled), true)]
	public TimeSpan EndTime
	{
		get => _endTime;
		set
		{
			_endTime = value;
			RecalculateValues();
		}
	}

	[Display(ResourceType = typeof(Strings), GroupName = nameof(Strings.TimeFilter), Name = nameof(Strings.SessionTimeAnchor), Description = nameof(Strings.SessionTimeAnchorDescription), Order = 125)]
	[EnabledWhen(nameof(TimeFilterEnabled), true)]
	public SessionTimeAnchors TimeAnchor
	{
		get => _timeAnchor;
		set
		{
			_timeAnchor = value;

			if (_timeFilterEnabled)
				RecalculateValues();
		}
	}

	SessionTimeAnchors? ISessionTimeAnchorIndicator.TimeAnchor => TimeFilterEnabled ? TimeAnchor : null;

	#endregion

	#region ctor

	BidAskVolumeUsage IBidAskVolumeDependent.BidAskVolumeUsage => Type is VolumeType.Delta or VolumeType.Bid or VolumeType.Ask ? BidAskVolumeUsage.Full : BidAskVolumeUsage.None;

	public BarVolumeFilter()
		: base(true)
	{
		DataSeries[0] = _paintBars;
		_paintBars.IsHidden = true;
		DenyToChangePanel = true;
	}

	#endregion

	#region Protected methods

	protected override void OnCalculate(int bar, decimal value)
	{
		if (bar == 0)
		{
			_paintBars.Clear();
			_targetBar = 0;
		}

		if (bar < _targetBar)
			return;

		var candle = GetCandle(bar);
		decimal volume;

		switch (Type)
		{
			case VolumeType.Volume:
			{
				volume = candle.Volume;
				break;
			}
			case VolumeType.Ticks:
			{
				volume = candle.Ticks;
				break;
			}
			case VolumeType.Delta:
			{
				volume = candle.Delta;
				break;
			}
			case VolumeType.Bid:
			{
				volume = candle.Bid;
				break;
			}
			case VolumeType.Ask:
			{
				volume = candle.Ask;
				break;
			}
			default:
				throw new ArgumentOutOfRangeException();
		}

		var filtered = (!MinimumFilter.Enabled || CompareWithFilter(MinimumFilter, volume, candle.Close) >= 0)
			&& (!MaximumFilter.Enabled || CompareWithFilter(MaximumFilter, volume, candle.Close) <= 0);

		if (TimeFilterEnabled && filtered)
		{
			var time = InstrumentInfo.GetAnchoredTime(candle.Time, TimeAnchor).TimeOfDay;
			var lastTime = InstrumentInfo.GetAnchoredTime(candle.LastTime, TimeAnchor).TimeOfDay;

			if (StartTime <= EndTime)
				filtered = (StartTime <= time || StartTime <= lastTime) && time < EndTime;
			else
			{
				filtered = (StartTime <= lastTime && time >= StartTime && time > EndTime)
					||
					((EndTime >= time || EndTime >= lastTime) && time < EndTime);
			}
		}

		_paintBars[bar] = filtered ? _color : null;
	}

	protected override void OnInitialize()
	{
		MaximumFilter.PropertyChanged += OnFilterChanged;
		MinimumFilter.PropertyChanged += OnFilterChanged;
	}

	// money filters select other bars when the rates or the display currency change
	protected override void OnValuationChanged()
	{
		if (Type is not VolumeType.Ticks && (MinimumFilter.IsMoney || MaximumFilter.IsMoney))
			DoActionInGuiThread(RecalculateValues);
	}

	#endregion

	#region Private methods

	// PLAT-907: settings saved by older builds have no anchor and were made in the chart time.
	[OnDeserializing]
	private void OnDeserializing(StreamingContext context)
	{
		_timeAnchor = SessionTimeAnchors.ChartTime;
	}

	// ticks are counts: their thresholds stay numbers
	private int CompareWithFilter(VolumeFilter filter, decimal value, decimal price)
	{
		return Type is VolumeType.Ticks
			? value.CompareTo(filter.Value)
			: filter.Compare(value, price);
	}

	private void OnFilterChanged(object sender, PropertyChangedEventArgs e)
	{
		// binding the instrument valuation is not an edit
		if (e.PropertyName == nameof(VolumeFilter.Valuation))
			return;

		RecalculateValues();
		RedrawChart();
	}

	#endregion
}