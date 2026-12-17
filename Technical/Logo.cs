namespace ATAS.Indicators.Technical
{
	using System;
	using System.ComponentModel;
	using System.ComponentModel.DataAnnotations;
	using System.Drawing;
	using System.Drawing.Imaging;
	using System.IO;
	using System.Runtime.InteropServices;

	using OFT.Attributes;
	using OFT.Attributes.Editors;
	using OFT.Localization;
	using OFT.Rendering;
	using OFT.Rendering.Context;

#if CROSS_PLATFORM
	using SkiaSharp;
#endif

	using Utils.Common.Logging;

	[DisplayName("Background Picture")]
	[Display(ResourceType = typeof(Strings), Description = nameof(Strings.LogoIndDescription))]
	[HelpLink("https://help.atas.net/support/solutions/articles/72000602528")]
	public class Logo : Indicator
	{
		#region Nested types

		public enum Location
		{
			[Display(ResourceType = typeof(Strings), Name = nameof(Strings.Center))]
			Center,

			[Display(ResourceType = typeof(Strings), Name = nameof(Strings.TopLeft))]
			TopLeft,

			[Display(ResourceType = typeof(Strings), Name = nameof(Strings.TopRight))]
			TopRight,

			[Display(ResourceType = typeof(Strings), Name = nameof(Strings.BottomLeft))]
			BottomLeft,

			[Display(ResourceType = typeof(Strings), Name = nameof(Strings.BottomRight))]
			BottomRight
		}

		// Premultiplied 32-bit BGRA pixels, top row first: the format every render backend takes
		// in DrawStaticImage(IBitmapImage). Unlike System.Drawing.Image it works on macOS too.
		private sealed class PixelImage : IBitmapImage
		{
			#region ctor

			public PixelImage(int width, int height, byte[] pixels)
			{
				Size = new Size(width, height);
				Pixels = pixels;
			}

			#endregion

			#region Auto properties

			public Size Size { get; }

			public byte[] Pixels { get; }

			#endregion

			#region Properties

			public PixelFormat PixelFormat => PixelFormat.Format32bppPArgb;

			#endregion

			#region Public methods

			public ReadOnlySpan<byte> GetData() => Pixels;

			// The pixels are managed; native copies belong to the render surface caches.
			public void Dispose()
			{
			}

			#endregion
		}

		#endregion

		#region Const fields

		private const long MaxFileSize = 1 << 20;

		#endregion

		#region Readonly fields

		private readonly object _locker = new();

		#endregion

		#region Fields

		private string _filePath;

		// The picture with Transparency applied; rebuilt on render when the transparency changes.
		private PixelImage _image;
		private int _imageTransparency;

		// The decoded picture at full opacity.
		private PixelImage _source;
		private int _transparency;

		#endregion

		#region Properties

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.LogoLocation), GroupName = nameof(Strings.Common), Description = nameof(Strings.ImageLocationDescription), Order = 20)]
		public Location LogoLocation { get; set; }

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.Scale), GroupName = nameof(Strings.Common), Description = nameof(Strings.ElementScaleValueDescription), Order = 22)]
		[NumericEditor(NumericEditorTypes.TrackBar, 0, 100)]
		public int Scale { get; set; }

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.Transparency), GroupName = nameof(Strings.Common), Description = nameof(Strings.ImageTransparencyDescription), Order = 24)]
		[NumericEditor(NumericEditorTypes.TrackBar, 0, 100)]
		public int Transparency
		{
			get => _transparency;
			set
			{
				_transparency = value;

				if (_source != null)
					RedrawChart();
			}
		}

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.HorizontalOffset), GroupName = nameof(Strings.Common), Description = nameof(Strings.ImageOffsetXDescription), Order = 30)]
		public int HorizontalOffset { get; set; }

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.VerticalOffset), GroupName = nameof(Strings.Common), Description = nameof(Strings.ImageOffsetYDescription), Order = 40)]
		public int VerticalOffset { get; set; }

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.ShowAboveChart), GroupName = nameof(Strings.Common), Description = nameof(Strings.DrawAbovePriceDescription), Order = 50)]
		public bool AbovePrice
		{
			get => DrawAbovePrice;
			set => DrawAbovePrice = value;
		}

		[Display(ResourceType = typeof(Strings), Name = nameof(Strings.ImageLocation), GroupName = nameof(Strings.Location), Description = nameof(Strings.LogoFilePathDescription), Order = 70)]
		[SelectFileEditor(Environment.SpecialFolder.MyPictures, Filter = "Image files (*.bmp, *.gif, *.jpeg, *.jpg, *.png, *.tiff)|*.bmp;*.gif;*.jpeg;*.jpg;*.png;*.tiff", IsTextEditable = false)]
		public string FilePath
		{
			get => _filePath;
			set
			{
				_filePath = value;
				RecalculateValues();
			}
		}

		#endregion

		#region ctor

		public Logo()
			: base(true)
		{
			_transparency = 100;
			Scale = 100;
			DataSeries[0].IsHidden = true;
			DenyToChangePanel = true;
			EnableCustomDrawing = true;
			SubscribeToDrawingEvents(DrawingLayouts.Historical);
			DrawAbovePrice = false;
		}

		#endregion

		#region Overrides of BaseIndicator

		protected override void OnInitialize()
		{
			((ValueDataSeries)DataSeries[0]).VisualType = VisualMode.Hide;
		}

		protected override void OnRecalculate()
		{
			lock (_locker)
			{
				_source = null;
				_image = null;

				if (string.IsNullOrEmpty(_filePath) || !File.Exists(_filePath))
					return;

				if (new FileInfo(_filePath).Length > MaxFileSize)
				{
					AddAlert("alert1", "File is too big to load!");
					return;
				}

				try
				{
					_source = Decode(File.ReadAllBytes(_filePath));
				}
				catch (Exception e)
				{
					this.LogWarn("Background Picture: cannot load '{0}': {1}", _filePath, e.Message);
				}

				if (_source == null)
					AddAlert("alert1", "Cannot load the picture: the file format is not supported!");
			}
		}

		protected override void OnCalculate(int bar, decimal value)
		{
		}

		protected override void OnRender(RenderContext context, DrawingLayouts layout)
		{
			lock (_locker)
			{
				if (_source == null)
					return;

				if (_image == null || _imageTransparency != _transparency)
				{
					_image = ApplyOpacity(_source, _transparency);
					_imageTransparency = _transparency;
				}

				var imageWidth = (int)Math.Round(Scale * 0.01m * _image.Size.Width);
				var imageHeight = (int)Math.Round(Scale * 0.01m * _image.Size.Height);

				int x;
				int y;

				switch (LogoLocation)
				{
					case Location.Center:
					{
						x = ChartInfo.PriceChartContainer.Region.Width / 2 - imageWidth / 2 + HorizontalOffset;

						y = ChartInfo.PriceChartContainer.Region.Height / 2 - imageHeight / 2 + VerticalOffset;

						break;
					}
					case Location.TopLeft:
					{
						x = HorizontalOffset;
						y = VerticalOffset;
						break;
					}
					case Location.TopRight:
					{
						x = ChartInfo.PriceChartContainer.Region.Width - imageWidth + HorizontalOffset;
						y = VerticalOffset;
						break;
					}
					case Location.BottomLeft:
					{
						x = HorizontalOffset;
						y = ChartInfo.PriceChartContainer.Region.Height - imageHeight + VerticalOffset;

						break;
					}
					case Location.BottomRight:
					{
						x = ChartInfo.PriceChartContainer.Region.Width - imageWidth + HorizontalOffset;
						y = ChartInfo.PriceChartContainer.Region.Height - imageHeight + VerticalOffset;

						break;
					}
					default:
						throw new ArgumentOutOfRangeException();
				}

				var rect = new Rectangle(x, y, imageWidth, imageHeight);
				context.DrawStaticImage(_image, rect);
			}
		}

		#endregion

		#region Private static methods

		// Transparency is the opacity in percent. The pixels are premultiplied, so scaling
		// every channel, alpha included, applies the opacity.
		private static PixelImage ApplyOpacity(PixelImage source, int transparency)
		{
			var opacity = Math.Clamp(transparency, 0, 100);

			if (opacity == 100)
				return source;

			var sourcePixels = source.Pixels;
			var pixels = new byte[sourcePixels.Length];

			for (var i = 0; i < sourcePixels.Length; i++)
				pixels[i] = (byte)((sourcePixels[i] * opacity + 50) / 100);

			return new PixelImage(source.Size.Width, source.Size.Height, pixels);
		}

#if CROSS_PLATFORM
		// ATAS X runs on macOS, where System.Drawing is not supported: decode with Skia.
		private static PixelImage Decode(byte[] data)
		{
			using var decoded = SKBitmap.Decode(data);

			if (decoded == null || decoded.Width <= 0 || decoded.Height <= 0)
				return null;

			using var pixmap = decoded.PeekPixels();

			if (pixmap == null)
				return null;

			var info = new SKImageInfo(decoded.Width, decoded.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
			var pixels = new byte[info.BytesSize];
			var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);

			try
			{
				if (!pixmap.ReadPixels(info, handle.AddrOfPinnedObject(), info.RowBytes))
					return null;
			}
			finally
			{
				handle.Free();
			}

			return new PixelImage(info.Width, info.Height, pixels);
		}
#else
		private static PixelImage Decode(byte[] data)
		{
			using var stream = new MemoryStream(data);
			using var decoded = new Bitmap(stream);

			var width = decoded.Width;
			var height = decoded.Height;
			var rowBytes = width * 4;
			var pixels = new byte[rowBytes * height];
			var bitmapData = decoded.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);

			try
			{
				for (var row = 0; row < height; row++)
					Marshal.Copy(bitmapData.Scan0 + row * bitmapData.Stride, pixels, row * rowBytes, rowBytes);
			}
			finally
			{
				decoded.UnlockBits(bitmapData);
			}

			return new PixelImage(width, height, pixels);
		}
#endif

		#endregion
	}
}
