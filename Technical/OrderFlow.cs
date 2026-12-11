namespace ATAS.Indicators.Technical
{
	using System;
	using System.Collections.Generic;
	using System.ComponentModel;
	using System.ComponentModel.DataAnnotations;
	using System.Drawing;
	using System.Linq;

	using ATAS.DataFeedsCore.Valuation;

	using Newtonsoft.Json;

	using OFT.Attributes;
    using OFT.Localization;
    using OFT.Rendering.Context;
	using OFT.Rendering.Settings;
	using OFT.Rendering.Tools;

	using Utils.Common.Logging;

	using Color = System.Drawing.Color;
	
    [DisplayName("Order Flow Indicator")]
	[Category(IndicatorCategories.VolumeOrderFlow)]
    [Display(ResourceType = typeof(Strings), Description = nameof(Strings.OrderFlowDescription))]
    [HelpLink("https://help.atas.net/support/solutions/articles/72000602441")]
	public class OrderFlow : Indicator
	{
		#region Nested types

		private class Ellipse
		{
			#region Properties

			public int Y { get; set; }

			public int X { get; set; }

			public Color FillBrush { get; set; }

			public decimal Volume { get; set; }

			public string Label { get; set; }

			public int Size { get; set; }

			#endregion
		}

		public enum TradesType
		{
			[Display(ResourceType = typeof(Strings), Name = nameof(Strings.CumulativeTrades))]
			Cumulative,

			[Display(ResourceType = typeof(Strings), Name = nameof(Strings.SeparatedTrades))]
			Separated
		}

		public enum VisualType
		{
			[Display(ResourceType = typeof(Strings), Name = nameof(Strings.Circles))]
			Circles,

			[Display(ResourceType = typeof(Strings), Name = nameof(Strings.Rectangles))]
			Rectangles
		}

		#endregion

		#region Static and constants

		private const int _radius = 2;

		#endregion

		#region Fields

		private readonly RenderStringFormat _format = new()
		{
			Alignment = StringAlignment.Center,
			LineAlignment = StringAlignment.Center
		};

		private readonly List<MarketDataArg> _singleTrades = new();

		private readonly List<CumulativeTrade> _trades = new();
		private bool _alertRaised;
		private bool _combineSmallTrades;
		// PLAT-5080: thresholds may be set in money; persisted as the old numbers plus the money scalars
		private VolumeFilter _minVolume;
		private VolumeFilter _alertVolume;
		private bool _valuesInMoney;
		private object _locker = new();
		private int _offset = 100;
#pragma warning disable CS0414
        private string _priceFormat = "{0:0.##}";
#pragma warning restore CS0414
        private bool _showSmallTrades = true;
        private int _size = 10;
        private int _spacing = 8;
        private int _speedInterval = 300;

        #endregion

        #region Properties

        #region Settings

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.VisualMode), GroupName = nameof(Strings.Settings), Description = nameof(Strings.VisualModeDescription), Order = 100)]
		public VisualType VisMode { get; set; } = VisualType.Circles;

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.Trades), GroupName = nameof(Strings.Settings), Description = nameof(Strings.CalculationModeDescription), Order = 105)]
		public TradesType TradesMode { get; set; }

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Filter), GroupName = nameof(Strings.Settings), Description = nameof(Strings.MinimumFilterDescription), Order = 400)]
        [JsonIgnore]
        public VolumeFilter MinimumVolume
        {
            get => _minVolume;
            set => SetTrackedProperty(ref _minVolume, value);
        }

        [Parameter]
        [Browsable(false)]
        [Range(0, 10000000)]
        public decimal Filter
        {
            get => _minVolume.Value;
            set
            {
                _minVolume.Value = value;
                RedrawChart();
            }
        }

        [Browsable(false)]
        public string? FilterMoney
        {
            get => _minVolume.MoneyScalar;
            set => _minVolume.MoneyScalar = value;
        }

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.ValuesInMoney), GroupName = nameof(Strings.Settings), Description = nameof(Strings.ValuesInMoneyDescription), Order = 430)]
        public bool ValuesInMoney
        {
            get => _valuesInMoney;
            set
            {
                _valuesInMoney = value;
                RedrawChart();
            }
        }

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.ShowSmallTrades), GroupName = nameof(Strings.Settings), Description = nameof(Strings.ShowSmallTradesDescription), Order = 410)]
        public bool ShowSmallTrades
        {
            get => _showSmallTrades;
            set
            {
                _showSmallTrades = value;
                RedrawChart();
            }
        }

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.CombineSmallTrades), GroupName = nameof(Strings.Settings), Description = nameof(Strings.CombineSmallTradesDescription), Order = 420)]
        public bool CombineSmallTrades
        {
            get => _combineSmallTrades;
            set
            {
                _combineSmallTrades = value;
                RedrawChart();
            }
        }

        #endregion

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Buys), GroupName = nameof(Strings.Visualization), Description = nameof(Strings.BuySignalColorDescription), Order = 110)]
		public CrossColor Buys { get; set; } = CrossColor.FromArgb(255, 106, 214, 106);

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Sells), GroupName = nameof(Strings.Visualization), Description = nameof(Strings.SellSignalColorDescription), Order = 120)]
		public CrossColor Sells { get; set; } = CrossColor.FromArgb(255, 240, 122, 125);

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.Font), GroupName = nameof(Strings.Visualization), Description = nameof(Strings.FontSettingDescription), Order = 130)]
		public FontSetting Font { get; set; } = new("Arial", 10);

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.TextColor), GroupName = nameof(Strings.Visualization), Description = nameof(Strings.LabelTextColorDescription), Order = 135)]
		public CrossColor TextColor { get; set; } = System.Drawing.Color.Black.Convert();

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.Line), GroupName = nameof(Strings.Visualization), Description = nameof(Strings.PenSettingsDescription), Order = 140)]
		public PenSettings LineColor { get; set; } = new()
		{
			Color = Color.Black.Convert(),
			LineDashStyle = LineDashStyle.Solid,
			Width = 1
		};

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.Border), GroupName = nameof(Strings.Visualization), Description = nameof(Strings.PenSettingsDescription), Order = 141)]
		public PenSettings BorderColor { get; set; } = new();

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.Spacing), GroupName = nameof(Strings.Visualization), Description = nameof(Strings.SpaceBetweenObjectsDescription), Order = 150)]
		[Range(1, 300)]
		public int Spacing
		{
			get => _spacing;
			set
			{
				_spacing = value;
				RedrawChart();
			}
		}

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.Size), GroupName = nameof(Strings.Visualization), Description = nameof(Strings.OrderFlowMarkerSizeDescription), Order = 160)]
		[Range(1, 200)]
		public int Size
		{
			get => _size;
			set
			{
				_size = value;
				RedrawChart();
			}
		}

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.DoNotShowAboveChart), GroupName = nameof(Strings.Visualization), Description = nameof(Strings.DoNotShowAboveChartDescription), Order = 161)]
		public bool DoNotShowAboveChart { get; set; }

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.SpeedInterval), GroupName = nameof(Strings.Visualization), Description = nameof(Strings.OrderSpeedIntervalDescription), Order = 170)]
		[Range(100, 10000)]
		public int SpeedInterval
		{
			get => _speedInterval;
			set
			{
				if (_speedInterval == value)
					return;

				if (DataProvider is not null)
				{
					UnsubscribeFromTimer(TimeSpan.FromMilliseconds(_speedInterval), OnTimerCall);
                    SubscribeToTimer(TimeSpan.FromMilliseconds(value), OnTimerCall);
				}

				_speedInterval = value;
			}
		}
		
		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.LinkingToBar), GroupName = nameof(Strings.Location), Description = nameof(Strings.OrderFlowLinkingToBarDescription), Order = 300)]
		public bool LinkingToBar { get; set; }

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.Offset), GroupName = nameof(Strings.Location), Description = nameof(Strings.LabelOffsetXDescription), Order = 310)]
		[Range(0, 1000)]
		public int Offset
		{
			get => _offset;
			set
			{
				_offset = value;
				RedrawChart();
			}
		}

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.UseAlerts), GroupName = nameof(Strings.Alerts), Description = nameof(Strings.UseAlertsDescription), Order = 500)]
		public bool UseAlerts { get; set; }

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.AlertFilter), GroupName = nameof(Strings.Alerts), Description = nameof(Strings.AlertFilterDescription), Order = 510)]
		[JsonIgnore]
		public VolumeFilter AlertVolume
		{
			get => _alertVolume;
			set => SetTrackedProperty(ref _alertVolume, value);
		}

		[Browsable(false)]
		public decimal AlertFilter
		{
			get => _alertVolume.Value;
			set => _alertVolume.Value = value;
		}

		[Browsable(false)]
		public string? AlertFilterMoney
		{
			get => _alertVolume.MoneyScalar;
			set => _alertVolume.MoneyScalar = value;
		}

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.AlertFile), GroupName = nameof(Strings.Alerts), Description = nameof(Strings.AlertFileDescription), Order = 520)]
		public string AlertFile { get; set; } = "alert2";

        [Display(ResourceType = typeof(Strings), Name = nameof(Strings.BackGround), GroupName = nameof(Strings.Alerts), Description = nameof(Strings.AlertFillColorDescription), Order = 530)]
		public CrossColor AlertColor { get; set; } = Color.Black.Convert();

		#endregion

		#region ctor

		public OrderFlow()
			: base(true)
		{
			MinimumVolume = new VolumeFilter(false) { Enabled = true, Value = 10 };
			AlertVolume = new VolumeFilter(false) { Enabled = true };

			DenyToChangePanel = true;
			EnableCustomDrawing = true;
			DrawAbovePrice = true;
            SubscribeToDrawingEvents(DrawingLayouts.Final);
			
			DataSeries[0].IsHidden = true;
		}

		#endregion

		#region Protected methods
		
		protected override void OnApplyDefaultColors()
		{
			if (ChartInfo is null)
				return;

			Buys = ChartInfo.ColorsStore.FootprintAskColor.Convert();
			Sells = ChartInfo.ColorsStore.FootprintBidColor.Convert();
			LineColor.Color = BorderColor.Color = ChartInfo.ColorsStore.FootprintTextColor.Convert();
		}
		
		protected override void OnCalculate(int bar, decimal value)
		{
		}

		protected override void OnNewTrade(MarketDataArg trade)
		{
			if (TradesMode is TradesType.Cumulative)
				return;

			_alertRaised = false;

			lock (_locker)
			{
				_singleTrades.Add(trade);

				if (UseAlerts && _alertVolume.Compare(trade.Volume, trade.Price) > 0)
				{
					_alertRaised = true;
					AddTradeAlert(trade.Direction, trade.Price);
				}

				CleanUpTrades();
			}
		}

		protected override void OnCumulativeTrade(CumulativeTrade trade)
		{
			if (TradesMode is TradesType.Separated)
				return;

			_alertRaised = false;

			lock (_locker)
			{
				_trades.Add(trade);

				if (UseAlerts && _alertVolume.Compare(trade.Volume, trade.FirstPrice) > 0)
				{
					_alertRaised = true;
					AddTradeAlert(trade.Direction, trade.FirstPrice);
				}

				CleanUpTrades();
			}
		}

		protected override void OnUpdateCumulativeTrade(CumulativeTrade trade)
		{
			if (TradesMode is TradesType.Separated)
				return;

			lock (_locker)
			{
				if (_trades.Any(x => x != null))
				{
					for (var i = _trades.Count - 1; i >= 0; i--)
					{
						if (_trades[i] == null)
							continue;

						if (!trade.IsEqual(_trades[i]))
							continue;

						_trades.RemoveAt(i);
						_trades.Insert(i, null);
						break;
					}

					_trades.Add(trade);
				}
				else
					_trades.Add(trade);
			}

			if (!_alertRaised && UseAlerts && _alertVolume.Compare(trade.Volume, trade.FirstPrice) > 0)
			{
				_alertRaised = true;
				AddTradeAlert(trade.Direction, trade.FirstPrice);
			}
		}

		protected override void OnRender(RenderContext context, DrawingLayouts layout)
		{
			lock (_locker)
			{
				if (_trades.Count(x => x != null) == 0 && TradesMode is TradesType.Cumulative 
				    ||
				    _singleTrades.Count(x => x != null) == 0 && TradesMode is TradesType.Separated)
					return;
			}

			var textColor = TextColor.Convert();
			var barsWidth = ChartInfo.GetXByBar(1) - ChartInfo.GetXByBar(0);
			var minX = DoNotShowAboveChart ? ChartInfo.GetXByBar(LastVisibleBarNumber) + barsWidth : 0;

			var x1 = Container.Region.Width;

			if (LinkingToBar)
				x1 = ChartInfo.GetXByBar(LastVisibleBarNumber);

			var points = new List<Point>();
			var ellipses = new List<Ellipse>();
			CumulativeTrade lastTrade = null;
			MarketDataArg lastSingleTrade = null;
			var currentX = x1 - _offset;
			var j = -1;
			var firstY = 0;
			var sells = Sells.Convert();
			var buys = Buys.Convert();
			var border = BorderColor.RenderObject;
			var moneyFactor = default(VolumeValueFactor?);

			if (_valuesInMoney && InstrumentInfo?.Valuation.TryGetDisplayFactor(out var factor) == true)
				moneyFactor = factor;

			lock (_locker)
			{
				var start = TradesMode is TradesType.Cumulative ? _trades.Count - 1 : _singleTrades.Count - 1;

				for (var i = start; i >= 0; i--)
				{
					if (TradesMode is TradesType.Cumulative && _trades[i] == null || TradesMode is TradesType.Separated && _singleTrades[i] == null)
					{
						currentX -= 2;
						continue;
					}

					var volume = TradesMode is TradesType.Cumulative
						? _trades[i].Volume
						: _singleTrades[i].Volume;

					var price = TradesMode is TradesType.Cumulative
						? _trades[i].FirstPrice
						: _singleTrades[i].Price;

					var isSmall = _minVolume.Compare(volume, price) < 0;

					if (!ShowSmallTrades && isSmall)
						continue;

					if (CombineSmallTrades && isSmall &&
					    (lastTrade != null && TradesMode is TradesType.Cumulative || lastSingleTrade != null && TradesMode is TradesType.Separated))
					{
						var lastPrice = TradesMode is TradesType.Cumulative
							? lastTrade.FirstPrice
							: lastSingleTrade.Price;

						if (lastPrice == price)
						{
							switch (VisMode)
							{
								case VisualType.Circles when lastPrice == price:
									if (TradesMode is TradesType.Cumulative)
										lastTrade = _trades[i];
									else
										lastSingleTrade = _singleTrades[i];
									continue;
								case VisualType.Rectangles when lastPrice == price:
									if (TradesMode is TradesType.Cumulative)
									{
										if (lastTrade.Lastprice == _trades[i].Lastprice)
											lastTrade = _trades[i];
									}
									else
										lastSingleTrade = _singleTrades[i];

									continue;
							}
						}
					}

					if (TradesMode is TradesType.Cumulative)
						lastTrade = _trades[i];
					else
						lastSingleTrade = _singleTrades[i];

					j++;
					var lastX = 0;

					var direction = TradesMode is TradesType.Cumulative
						? _trades[i].Direction
						: _singleTrades[i].Direction;

					var fillColor = direction is TradeDirection.Sell ? sells : buys;

					lastX = currentX - j * Spacing;

					string label = null;
					var objSize = 2 * _radius;

					if (!isSmall)
					{
						label = moneyFactor is { } money
							? MoneyCurrencies.FormatCompact(money.ToMoney(volume, price), money.Currency)
							: ChartInfo.TryGetMinimizedVolumeString(volume);

						var labelSize = context.MeasureString(label, Font.RenderObject);
						objSize = Math.Max(labelSize.Width, labelSize.Height) + _size;
					}

					// The flow must not cover the chart: the whole object, not only its center, stays to the right of the last bar.
					var leftEdge = DoNotShowAboveChart ? lastX - objSize / 2 : lastX;

					if (leftEdge < minX)
						break;

					var lastY = ChartInfo.GetYByPrice(price, false);

					if (firstY == 0)
						firstY = lastY;

					if (firstY + 1 > Container.Region.Height)
						firstY = Container.Region.Height;

					var y = lastY;

					if (y + 1 > Container.Region.Height)
						y = Container.Region.Height;

					points.Add(new Point(lastX, y));

					ellipses.Add(new Ellipse
					{
						FillBrush = fillColor,
						X = lastX,
						Y = lastY,
						Volume = isSmall ? 0 : volume,
						Label = label,
						Size = objSize
					});

					if (!isSmall)
						j++;

					if (lastX < 0)
						break;
				}
			}

			if (points.Count > 2)
			{
				points.Insert(0, new Point(x1 - Offset, firstY));
				context.DrawLines(LineColor.RenderObject, points.ToArray());
			}

			foreach (var ellipse in ellipses)
			{
				if (ellipse == null)
					continue;

				if (ellipse.Y + 1 > Container.Region.Height)
					continue;

				var ellipseRect = new Rectangle(ellipse.X - _radius, ellipse.Y - _radius, 2 * _radius, 2 * _radius);

				if (VisMode == VisualType.Circles)
				{
					context.FillEllipse(ellipse.FillBrush, ellipseRect);
					context.DrawEllipse(border, ellipseRect);
				}
				else
				{
					context.FillRectangle(ellipse.FillBrush, ellipseRect);
					context.DrawRectangle(border, ellipseRect);
				}
			}

			ellipses.RemoveAll(x => x == null || x.Volume == 0);

			for (var i = ellipses.Count - 1; i >= 0; i--)
			{
				if (ellipses[i].Y + 1 > Container.Region.Height)
					continue;

				var str = ellipses[i].Label;
				var objSize = ellipses[i].Size;
				var radius = objSize / 2;
				var rect = new Rectangle(ellipses[i].X - radius, ellipses[i].Y - radius, objSize, objSize);

				if (VisMode == VisualType.Circles)
				{
					context.FillEllipse(ellipses[i].FillBrush, rect);
					context.DrawEllipse(border, rect);
				}
				else
				{
					context.FillRectangle(ellipses[i].FillBrush, rect);
					context.DrawRectangle(border, rect);
				}

				context.DrawString(str, Font.RenderObject, textColor, rect, _format);
			}
		}

		protected override void OnInitialize()
		{
			SubscribeToTimer(TimeSpan.FromMilliseconds(_speedInterval), OnTimerCall);
		}

		protected override void OnDispose()
		{
			UnsubscribeFromTimer(TimeSpan.FromMilliseconds(_speedInterval), OnTimerCall);
        }

		private void OnTimerCall()
		{
			try
			{
				lock (_locker)
				{
					if (TradesMode is TradesType.Cumulative)
					{
						_trades.Add(null);
						CleanUpTrades();
					}
					else
					{
						_singleTrades.Add(null);
						CleanUpTrades();
					}
				}

				if (Container != null)
					RedrawChart(new RedrawArg(Container.Region));
			}
			catch (Exception ex)
			{
				this.LogError("Refresh error: ", ex);
			}
        }

        #endregion

        #region Private methods

        private void AddTradeAlert(TradeDirection dir, decimal price)
		{
			var message = $"Trade volume is greater than {_alertVolume.FormatThreshold()}. {dir} at {price}";
			AddAlert(AlertFile, InstrumentInfo.Instrument, message, AlertColor, Color.White.Convert());
		}

		private void CleanUpTrades()
		{
			if (TradesMode is TradesType.Cumulative && _trades.Count > 2000)
			{
				_trades.RemoveRange(0, 1000);
				return;
			}

			if (TradesMode is TradesType.Separated && _singleTrades.Count > 2000)
				_singleTrades.RemoveRange(0, 1000);
		}

		#endregion
	}
}