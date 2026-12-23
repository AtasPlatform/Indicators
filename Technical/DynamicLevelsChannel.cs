namespace ATAS.Indicators.Technical
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.ComponentModel.DataAnnotations;
    using System.Runtime.InteropServices;

    using OFT.Attributes;
    using OFT.Localization;
    using OFT.Rendering;

    [Category(IndicatorCategories.VolumeOrderFlow)]
    [DisplayName("Dynamic Levels Channel")]
    [Display(ResourceType = typeof(Strings), Description = nameof(Strings.DynamicLevelsChannelDescription))]
    [HelpLink("https://help.atas.net/support/solutions/articles/72000602381")]
    public class DynamicLevelsChannel : Indicator, IBidAskVolumeDependent
    {
        #region Nested types

        /// <summary>A price level of one closed candle.</summary>
        private readonly record struct Level(decimal Price, decimal Volume, decimal Delta);

        /// <summary>A price level of the whole period; <see cref="Candles"/> is the number of candles that have it.</summary>
        private record struct LevelTotal(decimal Volume, decimal Delta, int Candles);

        /// <summary>Tells whether a candle changed since its levels were read: every trade changes its volume.</summary>
        private readonly record struct CandleState(decimal High, decimal Low, decimal Volume, decimal Bid, decimal Ask);

        /// <summary>Finds the level with the largest score of a calculation mode, of equal ones with the larger volume.</summary>
        private struct PocSearch(CalculationMode mode)
        {
            #region Fields

            private decimal _volume;

            #endregion

            #region Auto properties

            public decimal Price { get; private set; }

            public decimal Score { get; private set; } = decimal.MinValue;

            /// <summary>Several levels are equal.</summary>
            public bool IsShared { get; private set; }

            #endregion

            #region Public methods

            public void Add(decimal price, LevelTotal level)
            {
                var score = GetScore(level);

                if (score > Score || score == Score && level.Volume > _volume)
                {
                    Price = price;
                    Score = score;
                    _volume = level.Volume;
                    IsShared = false;
                }
                else if (score == Score && level.Volume == _volume)
                    IsShared = true;
            }

            public readonly bool IsBest(LevelTotal level) => level.Volume == _volume && GetScore(level) == Score;

            #endregion

            #region Private methods

            private readonly decimal GetScore(LevelTotal level)
            {
                return mode switch
                {
                    CalculationMode.PosDelta => level.Delta,
                    CalculationMode.NegDelta => -level.Delta,
                    CalculationMode.Delta => Math.Abs(level.Delta),
                    _ => level.Volume
                };
            }

            #endregion
        }

        private class Signal
        {
            #region Properties

            public TradeDirection Direction { get; set; }

            public decimal Price { get; set; }

            public decimal PocTicks { get; set; }

            #endregion
        }

        public enum CalculationMode
        {
            [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Volume))]
            Volume,

            [Display(ResourceType = typeof(Strings), Name = nameof(Strings.PositiveDelta))]
            PosDelta,

            [Display(ResourceType = typeof(Strings), Name = nameof(Strings.NegativeDelta))]
            NegDelta,

            [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Delta))]
            Delta,

            [Browsable(false)]
            [Obsolete]
            [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Time))]
            Time
        }

        #endregion

        #region Static and constants

        private const decimal _percent = 70m;
        private const int _priceInterval = 2;

        #endregion

        #region Readonly initialized fields

        private readonly RangeDataSeries _areaSeries = new("AreaSeries", "Range");
        private readonly ValueDataSeries _buySeries = new("BuySeries", Strings.Buys)
        {
            DescriptionKey = Strings.BuySignalSettingsDescription
        };
        private readonly ValueDataSeries _sellSeries = new("SellSeries", Strings.Sells)
        {
            DescriptionKey = Strings.SellSignalSettingsDescription
        };

        private readonly ValueDataSeries _downSeries = new("DownSeries", "VAL")
        {
            DescriptionKey = Strings.VALLineSettingsDescription
        };

        private readonly ValueDataSeries _pocSeries = new("PocSeries", "POC")
        {
            DescriptionKey = Strings.POCLineSettingsDescription
        };

        private readonly ValueDataSeries _upSeries = new("UpSeries", "VAH")
        {
            DescriptionKey = Strings.VAHLineSettingsDescription
        };

        // The levels of every candle of the period, the oldest first, and their sums by price.
        private readonly Queue<List<Level>> _candleLevels = new();
        private readonly Dictionary<decimal, LevelTotal> _profile = new();
        private readonly PriceVolumeInfo _levelBuffer = new();

        private readonly List<Signal> _signals = new();
        // The signals before the bar they were last calculated for, to calculate that bar again.
        private readonly List<Signal> _previousSignals = new();

        #endregion

        #region Fields
        private CalculationMode _calculationMode;
        private int _days;
        private int _lastBar;
        private CandleState _lastCandle;
        private int _signalsBar;
        private bool _canRepeatSignals;
        private decimal _lastVah;
        private decimal _lastVal;
        private decimal _maxPrice;
        private int _lastAlertBar;
        private decimal _lastApproximateLevel;
        private int _lastPocAlert;
        private int _lastVahAlert;
        private int _lastValAlert;
        private decimal _prevClose;

        private int _period;
        private int _targetBar;
        private decimal _tickSize;

        #endregion

        #region Properties

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.CalculationMode), GroupName = nameof(Strings.Settings), Description = nameof(Strings.SourceTypeDescription), Order = 100)]
        public CalculationMode CalcMode
        {
            get => _calculationMode;
            set
            {
                _calculationMode = value;
                RecalculateValues();
            }
        }

        [Parameter]
        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Period), GroupName = nameof(Strings.Settings), Description = nameof(Strings.PeriodDescription), Order = 110)]
        public int Period
        {
            get => _period;
            set
            {
                if (value <= 0)
                    return;

                _period = value;
                RecalculateValues();
            }
        }

        [Display(ResourceType = typeof(Strings), GroupName = nameof(Strings.Calculation), Name = nameof(Strings.DaysLookBack), Order = int.MaxValue, Description = nameof(Strings.DaysLookBackDescription))]
        public int Days
        {
            get => _days;
            set
            {
                if (value < 0)
                    return;

                _days = value;
                RecalculateValues();
            }
        }

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.AreaColor), GroupName = nameof(Strings.Drawing), Description = nameof(Strings.AreaColorDescription))]
        public CrossColor AreaColor
        {
            get => _areaSeries.RangeColor;
            set => _areaSeries.RangeColor = value;
        }

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.ApproximationAlert), GroupName = nameof(Strings.Alerts), Description = nameof(Strings.IsApproximationAlertDescription), Order = 300)]
        public bool UseApproximationAlert { get; set; }

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.ApproximationFilter), GroupName = nameof(Strings.Alerts), Description = nameof(Strings.ApproximationFilterDescription), Order = 310)]
        public int ApproximationFilter { get; set; } = 3;

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.PocChangeAlert), GroupName = nameof(Strings.Alerts), Description = nameof(Strings.UsePocChangeAlertDescription), Order = 320)]
        public bool UseAlerts { get; set; }

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.PocAlert), GroupName = nameof(Strings.Alerts), Description = nameof(Strings.UsePocTouchAlertDescription), Order = 330)]
        public bool UsePocTouchAlert { get; set; }

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.ValAlert), GroupName = nameof(Strings.Alerts), Description = nameof(Strings.UseVALTouchAlertDescription), Order = 340)]
        public bool UseValTouchAlert { get; set; }

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.VahAlert), GroupName = nameof(Strings.Alerts), Description = nameof(Strings.UseVAHTouchAlertDescription), Order = 350)]
        public bool UseVahTouchAlert { get; set; }

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.AlertFile), GroupName = nameof(Strings.Alerts), Description = nameof(Strings.AlertFileDescription), Order = 360)]
        public string AlertFile { get; set; } = "alert1";

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.FontColor), GroupName = nameof(Strings.Alerts), Description = nameof(Strings.AlertTextColorDescription), Order = 370)]
        public CrossColor AlertForeColor { get; set; } = CrossColor.FromArgb(255, 247, 249, 249);

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.BackGround), GroupName = nameof(Strings.Alerts), Description = nameof(Strings.AlertFillColorDescription), Order = 380)]
        public CrossColor AlertBGColor { get; set; } = CrossColor.FromArgb(255, 75, 72, 72);

        #endregion

        #region ctor

        BidAskVolumeUsage IBidAskVolumeDependent.BidAskVolumeUsage => BidAskVolumeUsage.Full;

        public DynamicLevelsChannel()
            : base(true)
        {
            DenyToChangePanel = true;

            _days = 20;
            _period = 40;
            _lastBar = -1;

            _areaSeries.RangeColor = CrossColor.FromArgb(100, 255, 100, 100);
            _areaSeries.IsHidden = true;
            DataSeries[0] = _areaSeries;
            _upSeries.ShowZeroValue = _downSeries.ShowZeroValue = _pocSeries.ShowZeroValue = false;
            _upSeries.Width = _downSeries.Width = _pocSeries.Width = 2;
            _pocSeries.Color = System.Drawing.Color.Aqua.Convert();

            _buySeries.VisualType = VisualMode.UpArrow;
            _buySeries.Color = System.Drawing.Color.Green.Convert();
            _sellSeries.VisualType = VisualMode.DownArrow;
            _sellSeries.Color = System.Drawing.Color.Red.Convert();
            _buySeries.ShowZeroValue = _sellSeries.ShowZeroValue = false;

            DataSeries.Add(_upSeries);
            DataSeries.Add(_downSeries);
            DataSeries.Add(_pocSeries);
            DataSeries.Add(_buySeries);
            DataSeries.Add(_sellSeries);
        }

        #endregion

        #region Protected methods

        protected override void OnApplyDefaultColors()
        {
            if (ChartInfo is null)
                return;

            var downCandleColor = ChartInfo.ColorsStore.DownCandleColor.Convert();
            _upSeries.Color = _downSeries.Color = _sellSeries.Color = downCandleColor;
            _buySeries.Color = ChartInfo.ColorsStore.UpCandleColor.Convert();
            _pocSeries.Color = ChartInfo.ColorsStore.DrawingObjectColor.Convert();

            _areaSeries.RangeColor = ChartInfo.ColorsStore.DownCandleColor.SetTransparency(0.9m).Convert();
        }

        protected override void OnCalculate(int bar, decimal value)
        {
            if (bar == 0)
            {
                DataSeries.ForEach(x => x.Clear());
                _lastVah = 0;
                _lastVal = 0;
                _tickSize = InstrumentInfo.TickSize;
                _lastBar = -1;
                _maxPrice = 0;
                _candleLevels.Clear();
                _profile.Clear();
                _upSeries.SetPointOfEndLine(_period - 1);
                _downSeries.SetPointOfEndLine(_period - 1);
                _pocSeries.SetPointOfEndLine(_period - 1);
                _signals.Clear();
                _previousSignals.Clear();
                _signalsBar = 0;
                _canRepeatSignals = false;

                _lastPocAlert = 0;
                _lastValAlert = 0;
                _lastVahAlert = 0;
                _lastAlertBar = 0;
                _prevClose = GetCandle(CurrentBar - 1).Close;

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
                        _upSeries.SetPointOfEndLine(_targetBar - 1);
                        _downSeries.SetPointOfEndLine(_targetBar - 1);
                        _pocSeries.SetPointOfEndLine(_targetBar - 1);
                    }
                }

                return;
            }

            if (bar < _targetBar)
                return;

            var candle = GetCandle(bar - 1);
            var candleState = new CandleState(candle.High, candle.Low, candle.Volume, candle.Bid, candle.Ask);

            // The bar is calculated from the closed candles before it: a tick of the bar itself changes nothing.
            if (bar != _lastBar || candleState != _lastCandle)
            {
                UpdateProfile(bar);

                if (bar >= _period)
                {
                    CalculateLevels(bar);

                    if (PrepareSignals(bar))
                        CalculateSignals(bar, candle);
                }

                _lastBar = bar;
                _lastCandle = candleState;
            }

            if (bar < _period || bar != CurrentBar - 1)
                return;

            var currentPocPrice = _pocSeries[bar];

            if (UseAlerts && bar > _lastAlertBar)
            {
                var prevPrice = _pocSeries[bar - 1];

                if (prevPrice > 0.000001m && Math.Abs(prevPrice - currentPocPrice) > _tickSize / 2)
                {
                    _lastAlertBar = bar;
                    AddAlert(AlertFile, InstrumentInfo.Instrument, $"Changed max level to {currentPocPrice}", AlertBGColor, AlertForeColor);
                }
            }

            if (UseApproximationAlert)
            {
                if (currentPocPrice != _lastApproximateLevel && Math.Abs(candle.Close - currentPocPrice) / _tickSize <= ApproximationFilter)
                {
                    _lastApproximateLevel = currentPocPrice;
                    AddAlert(AlertFile, InstrumentInfo.Instrument, $"Approximate to max Level {currentPocPrice}", AlertBGColor, AlertForeColor);
                }
            }

            if (UsePocTouchAlert && _lastPocAlert != bar)
            {
                if ((candle.Close >= currentPocPrice && _prevClose < currentPocPrice)
                    ||
                    (candle.Close <= currentPocPrice && _prevClose > currentPocPrice))
                {
                    AddAlert(AlertFile, InstrumentInfo.Instrument, $"Price reached POC level: {currentPocPrice}", AlertBGColor, AlertForeColor);

                    _lastPocAlert = bar;
                }
            }

            if (UseValTouchAlert && _lastValAlert != bar)
            {
                if ((candle.Close >= _downSeries[bar] && _prevClose < _downSeries[bar])
                    ||
                    (candle.Close <= _downSeries[bar] && _prevClose > _downSeries[bar]))
                {
                    AddAlert(AlertFile, InstrumentInfo.Instrument, $"Price reached VAL level: {_downSeries[bar]}", AlertBGColor, AlertForeColor);

                    _lastValAlert = bar;
                }
            }

            if (UseVahTouchAlert && _lastVahAlert != bar)
            {
                if ((candle.Close >= _upSeries[bar] && _prevClose < _upSeries[bar])
                    ||
                    (candle.Close <= _upSeries[bar] && _prevClose > _upSeries[bar]))
                {
                    AddAlert(AlertFile, InstrumentInfo.Instrument, $"Price reached VAH level: {_upSeries[bar]}", AlertBGColor, AlertForeColor);

                    _lastVahAlert = bar;
                }
            }

            _prevClose = candle.Close;
        }

        #endregion

        #region Private methods

        /// <summary>Makes the profile that of the <see cref="Period"/> closed candles before <paramref name="bar"/>.</summary>
        private void UpdateProfile(int bar)
        {
            var isNextBar = bar == _lastBar + 1;

            // An exception below leaves the profile incomplete: the next call builds it anew.
            _lastBar = -1;

            if (isNextBar)
            {
                AddCandle(GetCandle(bar - 1));
                return;
            }

            // The first bar, a changed candle, or a bar calculated again after the chart removed the last one.
            _candleLevels.Clear();
            _profile.Clear();

            for (var i = Math.Max(Math.Max(1, _targetBar), bar - _period + 1); i <= bar; i++)
                AddCandle(GetCandle(i - 1));
        }

        private void AddCandle(IndicatorCandle candle)
        {
            List<Level> levels = null;

            while (_candleLevels.Count >= _period)
            {
                levels = _candleLevels.Dequeue();
                RemoveLevels(levels);
            }

            levels ??= new List<Level>();
            levels.Clear();

            var low = candle.Low;
            var high = candle.High;

            // In the order of the price.
            foreach (var info in candle.GetAllPriceLevels(_levelBuffer) ?? [])
            {
                if (info.Price < low || info.Price > high)
                    continue;

                var level = new Level(info.Price, info.Volume, info.Ask - info.Bid);
                levels.Add(level);

                ref var total = ref CollectionsMarshal.GetValueRefOrAddDefault(_profile, level.Price, out _);
                total.Volume += level.Volume;
                total.Delta += level.Delta;
                total.Candles++;
            }

            _candleLevels.Enqueue(levels);
        }

        private void RemoveLevels(List<Level> levels)
        {
            foreach (var level in levels)
            {
                ref var total = ref CollectionsMarshal.GetValueRefOrNullRef(_profile, level.Price);

                if (--total.Candles == 0)
                {
                    _profile.Remove(level.Price);
                    continue;
                }

                total.Volume -= level.Volume;
                total.Delta -= level.Delta;
            }
        }

        private void CalculateLevels(int bar)
        {
            _pocSeries[bar] = CalculateProfile();
            _areaSeries[bar] = new RangeValue
            { Lower = _lastVal, Upper = _lastVah };
            _upSeries[bar] = _lastVah;
            _downSeries[bar] = _lastVal;
        }

        /// <summary>
        /// Brings the signals to the state before <paramref name="bar"/>; false when the bar already has its signals
        /// and that state is not known any more.
        /// </summary>
        private bool PrepareSignals(int bar)
        {
            if (bar > _signalsBar)
            {
                _previousSignals.Clear();
                _previousSignals.AddRange(_signals);
                _signalsBar = bar;
                _canRepeatSignals = true;
                return true;
            }

            if (_canRepeatSignals)
            {
                _signals.Clear();
                _signals.AddRange(_previousSignals);
            }

            if (bar == _signalsBar)
                return _canRepeatSignals;

            // The chart removed its last bar.
            _signalsBar = bar;
            _canRepeatSignals = false;
            return false;
        }

        private void CalculateSignals(int bar, IndicatorCandle candle)
        {
            var buy = 0m;
            var sell = 0m;

            if (candle.High > _lastVah && candle.Low <= _lastVah
                ||
                candle.Low < _lastVal && candle.High >= _lastVal)
            {
                var signal = new Signal
                {
                    Direction = Math.Abs(candle.High - _lastVah) < Math.Abs(candle.Low - _lastVal)
                        ? TradeDirection.Buy
                        : TradeDirection.Sell
                };

                signal.Price = signal.Direction == TradeDirection.Buy
                    ? _lastVah
                    : _lastVal;

                signal.PocTicks = Math.Abs(signal.Price - _pocSeries[bar]) / _tickSize;

                _signals.Add(signal);
            }

            if (candle.High > _lastVah)
                _signals.RemoveAll(x => x.Direction == TradeDirection.Sell);

            if (candle.Low < _lastVal)
                _signals.RemoveAll(x => x.Direction == TradeDirection.Buy);

            for (var i = _signals.Count - 1; i >= 0; i--)
            {
                var signal = _signals[i];

                if (signal.Direction == TradeDirection.Buy)
                {
                    if (Math.Abs(candle.High - _lastVah) / _tickSize >= signal.PocTicks && buy == 0)
                    {
                        buy = candle.Low - _tickSize * 2;
                        _signals.RemoveAt(i);
                    }
                }

                if (signal.Direction == TradeDirection.Sell)
                {
                    if (Math.Abs(_lastVal - candle.Low) / _tickSize >= signal.PocTicks && sell == 0)
                    {
                        sell = candle.High + _tickSize * 2;
                        _signals.RemoveAt(i);
                    }
                }
            }

            // The cell of a calculated bar is written even without a signal: it may have one of an earlier calculation.
            if (buy != 0 || bar < _buySeries.Count)
                _buySeries[bar] = buy;

            if (sell != 0 || bar < _sellSeries.Count)
                _sellSeries[bar] = sell;
        }

        /// <summary>Calculates the value area of the profile and returns the POC of the calculation mode, 0 when there is none.</summary>
        private decimal CalculateProfile()
        {
            // The setting may be changed from another thread.
            var mode = _calculationMode;
            var isDeltaMode = mode is CalculationMode.PosDelta or CalculationMode.NegDelta or CalculationMode.Delta;

            if (_profile.Count != 0)
            {
                var volumePoc = new PocSearch(CalculationMode.Volume);
                var deltaPoc = new PocSearch(mode);
                var totalVolume = 0m;
                var high = decimal.MinValue;
                var low = decimal.MaxValue;

                foreach (var (price, level) in _profile)
                {
                    totalVolume += level.Volume;

                    if (price > high)
                        high = price;

                    if (price < low)
                        low = price;

                    volumePoc.Add(price, level);

                    if (isDeltaMode)
                        deltaPoc.Add(price, level);
                }

                _maxPrice = GetPrice(volumePoc);

                if (totalVolume != 0)
                    CalculateArea(totalVolume, high, low);

                if (isDeltaMode)
                    return mode == CalculationMode.Delta || deltaPoc.Score > 0 ? GetPrice(deltaPoc) : 0;
            }

            return isDeltaMode ? 0 : _maxPrice;
        }

        /// <summary>Of several equal levels, the one that traded first in the period; within a candle, the lowest.</summary>
        private decimal GetPrice(PocSearch poc)
        {
            if (poc.IsShared)
            {
                foreach (var levels in _candleLevels)
                {
                    foreach (var level in levels)
                    {
                        if (poc.IsBest(_profile[level.Price]))
                            return level.Price;
                    }
                }
            }

            return poc.Price;
        }

        private void CalculateArea(decimal totalVolume, decimal high, decimal low)
        {
            var vah = 0m;
            var val = 0m;

            if (high != 0 && low != 0)
            {
                vah = val = _maxPrice;

                var vol = VolumeAtPrice(_maxPrice);

                var valueAreaVolume = totalVolume * _percent * 0.01m;

                while (vol <= valueAreaVolume)
                {
                    if (vah >= high && val <= low)
                        break;

                    var upperVol = 0m;
                    var lowerVol = 0m;
                    var upperPrice = vah;
                    var lowerPrice = val;

                    for (var i = 0; i <= _priceInterval; i++)
                    {
                        if (high > upperPrice + _tickSize)
                        {
                            upperPrice += _tickSize;

                            upperVol += VolumeAtPrice(upperPrice);
                        }

                        if (low > lowerPrice - _tickSize)
                            continue;

                        lowerPrice -= _tickSize;

                        lowerVol += VolumeAtPrice(lowerPrice);
                    }

                    if (lowerVol == 0 && upperVol == 0)
                    {
                        vah = Math.Min(upperPrice, high);
                        val = Math.Max(lowerPrice, low);
                        break;
                    }

                    if (upperVol >= lowerVol)
                    {
                        vah = upperPrice;
                        vol += upperVol;
                    }
                    else
                    {
                        val = lowerPrice;
                        vol += lowerVol;
                    }

                    if (vol >= valueAreaVolume)
                        break;
                }
            }

            _lastVah = vah;
            _lastVal = val;
        }

        private decimal VolumeAtPrice(decimal price) => _profile.TryGetValue(price, out var level) ? level.Volume : 0;

        #endregion
    }
}
