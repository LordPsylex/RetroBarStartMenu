using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using ManagedShell.Interop;

namespace RetroBar.Controls
{
    /// <summary>
    /// Interaction logic for TaskThumbnail.xaml
    /// </summary>
    public partial class TaskThumbnail : UserControl
    {
        const double MAX_WIDTH = 180;
        const double MAX_HEIGHT = 120;

        public double DpiScale = 1.0;

        private DispatcherTimer _toolTipTimer;
        private EventHandler _renderingHandler;

        public TaskThumbnail()
        {
            InitializeComponent();

            _toolTipTimer = new DispatcherTimer();
            _toolTipTimer.Tick += ToolTipTimer_Tick;
            _toolTipTimer.Interval = new TimeSpan(0, 0, 0, 0, ToolTipService.GetInitialShowDelay(this));
        }

        public IntPtr Handle
        {
            get
            {
                HwndSource source = (HwndSource)PresentationSource.FromVisual(this);

                if (source == null)
                {
                    return IntPtr.Zero;
                }

                IntPtr handle = source.Handle;
                return handle;
            }
        }

        private IntPtr _thumbHandle;
        private int _settlingFrames;
        private NativeMethods.PSIZE _shownSize;
        private NativeMethods.Rect _shownRect;

        public static DependencyProperty SourceWindowHandleProperty = DependencyProperty.Register(nameof(SourceWindowHandle), typeof(IntPtr), typeof(TaskThumbnail), new PropertyMetadata(new IntPtr()));

        public IntPtr SourceWindowHandle
        {
            get
            {
                return (IntPtr)GetValue(SourceWindowHandleProperty);
            }
            set
            {
                SetValue(SourceWindowHandleProperty, value);
            }
        }

        public static DependencyProperty TitleProperty = DependencyProperty.Register(nameof(Title), typeof(string), typeof(TaskThumbnail), new PropertyMetadata(""));

        public string Title
        {
            get
            {
                return (string)GetValue(TitleProperty);
            }
            set
            {
                SetValue(TitleProperty, value);
            }
        }

        public NativeMethods.Rect Rect
        {
            get
            {
                try
                {
                    var generalTransform = TransformToAncestor(PresentationSource.FromVisual(this).RootVisual);
                    var leftTopPoint = generalTransform.Transform(new Point(0, 0));
                    return new NativeMethods.Rect(
                          (int)(leftTopPoint.X * DpiScale),
                          (int)(leftTopPoint.Y * DpiScale),
                          (int)(leftTopPoint.X * DpiScale) + (int)(MAX_WIDTH * DpiScale),
                          (int)(leftTopPoint.Y * DpiScale) + (int)(MAX_HEIGHT * DpiScale)
                         );
                }
                catch
                {
                    return new NativeMethods.Rect(0, 0, 0, 0);
                }
            }
        }

        /// <summary>
        /// Puts the thumbnail where this control is, if the control or the source window has changed.
        /// This is called for every frame while the thumbnail is showing.
        /// </summary>
        public void Refresh()
        {
            if (_thumbHandle == IntPtr.Zero)
                return;

            NativeMethods.DwmQueryThumbnailSourceSize(_thumbHandle, out NativeMethods.PSIZE size);

            if (size.x <= 0 || size.y <= 0)
                return;

            NativeMethods.Rect destination = Rect;

            // The window that this is in may still be opening during the first few frames
            if (_settlingFrames > 0)
            {
                _settlingFrames--;
            }
            else if (size.x == _shownSize.x && size.y == _shownSize.y && destination.Left == _shownRect.Left && destination.Top == _shownRect.Top)
            {
                return;
            }

            _shownSize = size;
            _shownRect = destination;

            if (size.x <= (MAX_WIDTH * DpiScale) && size.y <= (MAX_HEIGHT * DpiScale))
            {
                // small, do not scale
                Width = size.x / DpiScale;
                Height = size.y / DpiScale;
                destination.Right = destination.Left + size.x;
                destination.Bottom = destination.Top + size.y;
            }
            else
            {
                // large, scale preserving aspect ratio
                double aspectRatio = (double)size.x / size.y;

                if (aspectRatio >= MAX_WIDTH / MAX_HEIGHT)
                {
                    // wide
                    int height = (int)(MAX_WIDTH / aspectRatio);

                    Width = MAX_WIDTH;
                    Height = height;
                    destination.Bottom = destination.Top + (int)(height * DpiScale);
                }
                else
                {
                    // tall
                    int width = (int)(MAX_HEIGHT * aspectRatio);

                    Width = width;
                    Height = MAX_HEIGHT;
                    destination.Right = destination.Left + (int)(width * DpiScale);
                }
            }

            var props = new NativeMethods.DWM_THUMBNAIL_PROPERTIES
            {
                fVisible = true,
                dwFlags = NativeMethods.DWM_TNP_VISIBLE | NativeMethods.DWM_TNP_RECTDESTINATION,
                rcDestination = destination
            };
            NativeMethods.DwmUpdateThumbnailProperties(_thumbHandle, ref props);
        }

        private void ReleaseThumbnail()
        {
            if (_renderingHandler != null)
            {
                CompositionTarget.Rendering -= _renderingHandler;
                _renderingHandler = null;
            }

            if (_thumbHandle != IntPtr.Zero)
            {
                NativeMethods.DwmUnregisterThumbnail(_thumbHandle);
                _thumbHandle = IntPtr.Zero;
            }

            _settlingFrames = 30;
        }

        private void UserControl_Unloaded(object sender, RoutedEventArgs e)
        {
            ReleaseThumbnail();

            _toolTipTimer.Stop();
            if (ToolTip is ToolTip tip)
            {
                tip.IsOpen = false;
            }
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            ReleaseThumbnail();
            DpiScale = PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11;

            if (NativeMethods.DwmIsCompositionEnabled() && SourceWindowHandle != IntPtr.Zero && Handle != IntPtr.Zero && NativeMethods.DwmRegisterThumbnail(Handle, SourceWindowHandle, out _thumbHandle) == 0)
            {
                var clientAreaProps = new NativeMethods.DWM_THUMBNAIL_PROPERTIES
                {
                    dwFlags = NativeMethods.DWM_TNP_SOURCECLIENTAREAONLY,
                    fSourceClientAreaOnly = true
                };
                NativeMethods.DwmUpdateThumbnailProperties(_thumbHandle, ref clientAreaProps);

                Refresh();
                // once loaded, we need to refresh the thumbnail, because its size moves it
                _renderingHandler = (s, a) => Refresh();
                CompositionTarget.Rendering += _renderingHandler;
            }

            _toolTipTimer.Start();
        }

        private void ToolTipTimer_Tick(object sender, EventArgs e)
        {
            if (ToolTip is ToolTip tip)
            {
                tip.PlacementTarget = this;
                tip.IsOpen = true;
            }
        }
    }
}