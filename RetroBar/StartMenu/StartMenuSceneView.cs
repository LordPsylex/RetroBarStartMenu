using System;
using System.Windows;
using System.Windows.Media;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// Shows a scene behind the contents of the menu. It takes no part in layout, and only does something between Start and Stop.
    /// </summary>
    public class StartMenuSceneView : FrameworkElement
    {
        // About 20 times per second, which is enough for things this slow. Each time, the whole menu has to be drawn again.
        private static readonly TimeSpan MinInterval = TimeSpan.FromMilliseconds(47);
        private static readonly TimeSpan MaxInterval = TimeSpan.FromMilliseconds(100);

        private readonly ContainerVisual _root = new ContainerVisual();
        private StartMenuScene _scene;
        private Action<double> _update;
        private bool _isRunning;
        private TimeSpan? _lastTime;
        private TimeSpan _elapsed;

        public StartMenuSceneView()
        {
            IsHitTestVisible = false;
            ClipToBounds = true;
            // The best quality is made without the graphics card, which is too slow for this
            RenderOptions.SetBitmapScalingMode(_root, BitmapScalingMode.LowQuality);
            AddVisualChild(_root);
        }

        /// <summary>
        /// Whether this is the Windows XP layout.
        /// </summary>
        public bool IsTwoColumn { get; set; }

        protected override int VisualChildrenCount => 1;

        /// <summary>
        /// Changes what is shown. Null removes it.
        /// </summary>
        public void SetScene(StartMenuScene scene)
        {
            Visibility = scene == null ? Visibility.Collapsed : Visibility.Visible;

            if (scene == _scene)
            {
                return;
            }

            _scene = scene;
            _update = null;
            _root.Children.Clear();

            if (scene == null)
            {
                Stop();
                return;
            }

            AddDrawing(context => context.DrawImage(scene.Picture, new Rect(0, 0, scene.Width, scene.Height)));

            foreach (StartMenuSceneLayer layer in scene.Layers)
            {
                _update += layer.Create(_root);
            }

            if (IsTwoColumn && scene.TwoColumnShade.A > 0)
            {
                SolidColorBrush shade = new SolidColorBrush(scene.TwoColumnShade);
                AddDrawing(context => context.DrawRectangle(shade, null, new Rect(0, 0, scene.Width, scene.Height)));
            }

            Reset();
            InvalidateArrange();
        }

        /// <summary>
        /// Goes back to the beginning.
        /// </summary>
        public void Reset()
        {
            _elapsed = TimeSpan.Zero;
            _update?.Invoke(0);
        }

        public void Start()
        {
            if (!_isRunning && _update != null)
            {
                _isRunning = true;
                _lastTime = null;
                CompositionTarget.Rendering += CompositionTarget_Rendering;
            }
        }

        public void Stop()
        {
            if (_isRunning)
            {
                _isRunning = false;
                CompositionTarget.Rendering -= CompositionTarget_Rendering;
            }
        }

        protected override Visual GetVisualChild(int index)
        {
            return _root;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            return new Size(0, 0);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            if (_scene != null)
            {
                Rect view = IsTwoColumn ? _scene.TwoColumnView : new Rect(0, 0, _scene.Width, _scene.Height);
                double scale = Math.Max(finalSize.Width / view.Width, finalSize.Height / view.Height);
                // What doesn't fit goes off on the left, or on both sides behind two columns
                double left = (finalSize.Width - (view.Width * scale)) * (IsTwoColumn ? 0.5 : 1);
                double top = (finalSize.Height - (view.Height * scale)) * (_scene.AlignmentY switch { AlignmentY.Top => 0, AlignmentY.Center => 0.5, _ => 1 });
                _root.Transform = new MatrixTransform(scale, 0, 0, scale, left - (view.X * scale), top - (view.Y * scale));
            }

            return finalSize;
        }

        private void AddDrawing(Action<DrawingContext> draw)
        {
            DrawingVisual visual = new DrawingVisual();

            using (DrawingContext context = visual.RenderOpen())
            {
                draw(context);
            }

            _root.Children.Add(visual);
        }

        private void CompositionTarget_Rendering(object sender, EventArgs e)
        {
            TimeSpan time = ((RenderingEventArgs)e).RenderingTime;
            TimeSpan passed = time - (_lastTime ?? time);

            if (_lastTime != null && passed < MinInterval)
            {
                return;
            }

            _lastTime = time;
            // After a hiccup, go on from the same place instead of jumping ahead
            _elapsed += passed < MaxInterval ? passed : MaxInterval;
            _update?.Invoke(_elapsed.TotalSeconds);
        }
    }
}
