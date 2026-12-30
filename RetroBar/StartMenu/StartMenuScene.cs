using System;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;

namespace RetroBar.StartMenu
{
    /// <summary>
    /// A moving background that a theme can have for the menu. All sizes and places are in pixels of the picture.
    /// Public with settable properties, since themes are loaded as XAML.
    /// </summary>
    [ContentProperty(nameof(Layers))]
    public class StartMenuScene
    {
        public double Width { get; set; }

        public double Height { get; set; }

        /// <summary>
        /// What the layers move in front of.
        /// </summary>
        public ImageSource Picture { get; set; }

        /// <summary>
        /// Which part stays visible in the Windows 10 layout, if the menu is wider than the picture.
        /// </summary>
        public AlignmentY AlignmentY { get; set; } = AlignmentY.Bottom;

        /// <summary>
        /// The part of the picture that goes behind both columns of the Windows XP layout.
        /// </summary>
        public Rect TwoColumnView { get; set; }

        /// <summary>
        /// Drawn over everything in the Windows XP layout, so that the text is easy to read.
        /// </summary>
        public Color TwoColumnShade { get; set; } = Colors.Transparent;

        public Collection<StartMenuSceneLayer> Layers { get; } = new Collection<StartMenuSceneLayer>();
    }

    /// <summary>
    /// Something that moves in a scene. More than one menu can show the same scene, so each gets its own visuals.
    /// </summary>
    public abstract class StartMenuSceneLayer
    {
        public double X { get; set; }

        public double Y { get; set; }

        public double Width { get; set; }

        public double Height { get; set; }

        public ImageSource Source { get; set; }

        /// <summary>
        /// Creates the visuals, and the action that puts them where they are after a number of seconds.
        /// </summary>
        public abstract Action<double> Create(ContainerVisual parent);

        protected static double Wrap(double value, double length)
        {
            return length <= 0 ? 0 : ((value % length) + length) % length;
        }

        /// <summary>
        /// Goes from 0 to 1 and back in the given number of seconds.
        /// </summary>
        protected static double Wave(double time, double period, double phase = 0)
        {
            return period <= 0 ? 0 : 0.5 - (0.5 * Math.Cos((time / period * 2 * Math.PI) + phase));
        }
    }

    /// <summary>
    /// A picture that can turn, drift past and pulse. X and Y are its middle if it turns, and otherwise its top left corner.
    /// </summary>
    public class StartMenuSceneSprite : StartMenuSceneLayer
    {
        public double Opacity { get; set; } = 1;

        public double PulseOpacity { get; set; } = 1;

        /// <summary>
        /// The seconds that a pulse takes, or 0 to stay at Opacity.
        /// </summary>
        public double Pulse { get; set; }

        /// <summary>
        /// The seconds for one turn, or 0 not to turn. Less than 0 is counter-clockwise.
        /// </summary>
        public double Turn { get; set; }

        /// <summary>
        /// Pixels per second to the right. The picture repeats.
        /// </summary>
        public double Drift { get; set; }

        public override Action<double> Create(ContainerVisual parent)
        {
            DrawingVisual visual = new DrawingVisual();
            RotateTransform turn = new RotateTransform();

            using (DrawingContext context = visual.RenderOpen())
            {
                if (Turn != 0)
                {
                    context.DrawImage(Source, new Rect(-Width / 2, -Height / 2, Width, Height));
                }
                else
                {
                    context.DrawImage(Source, new Rect(0, 0, Width, Height));

                    if (Drift != 0)
                    {
                        context.DrawImage(Source, new Rect(-Width, 0, Width, Height));
                    }
                }
            }

            if (Turn != 0)
            {
                visual.Transform = turn;
            }

            parent.Children.Add(visual);

            return time =>
            {
                visual.Offset = new Vector(X + Wrap(Drift * time, Width), Y);
                visual.Opacity = Opacity + ((PulseOpacity - Opacity) * Wave(time, Pulse));

                if (Turn != 0)
                {
                    turn.Angle = Wrap(time / Turn, 1) * 360;
                }
            };
        }
    }

    /// <summary>
    /// Many small copies of a picture, such as snow, that move through an area and fade at its edges.
    /// </summary>
    public class StartMenuSceneParticles : StartMenuSceneLayer
    {
        public int Count { get; set; }

        public double MinSize { get; set; }

        public double MaxSize { get; set; }

        public double Opacity { get; set; } = 1;

        /// <summary>
        /// Pixels per second of the largest ones. Smaller ones look further away, and are slower.
        /// </summary>
        public double SpeedX { get; set; }

        public double SpeedY { get; set; }

        /// <summary>
        /// How many pixels they swing from side to side.
        /// </summary>
        public double Sway { get; set; }

        /// <summary>
        /// The seconds between going dark, on average, or 0 to stay lit.
        /// </summary>
        public double Blink { get; set; }

        public override Action<double> Create(ContainerVisual parent)
        {
            // Always the same ones, so that the menu looks the same each time it opens
            Random random = new Random(Count);
            Action<double> update = null;

            for (int i = 0; i < Count; i++)
            {
                double depth = random.NextDouble();
                double size = MinSize + ((MaxSize - MinSize) * depth);
                double speed = 0.45 + (0.55 * depth);
                double startX = random.NextDouble() * Width;
                double startY = random.NextDouble() * Height;
                double phase = random.NextDouble() * 2 * Math.PI;
                double swayTime = 3 + (random.NextDouble() * 4);
                double blinkTime = Blink * (0.6 + (random.NextDouble() * 0.8));
                DrawingVisual visual = new DrawingVisual();

                using (DrawingContext context = visual.RenderOpen())
                {
                    context.DrawImage(Source, new Rect(-size / 2, -size / 2, size, size));
                }

                parent.Children.Add(visual);

                update += time =>
                {
                    double x = Wrap(startX + (SpeedX * speed * time), Width);
                    double y = Wrap(startY + (SpeedY * speed * time), Height);
                    double opacity = Opacity * (0.5 + (0.5 * depth));

                    if (SpeedX != 0)
                    {
                        opacity *= GetEdgeFade(x, Width);
                    }

                    if (SpeedY != 0)
                    {
                        opacity *= GetEdgeFade(y, Height);
                    }

                    if (Blink > 0)
                    {
                        opacity *= Wave(time, blinkTime, phase);
                    }

                    visual.Offset = new Vector(X + x + (Sway * Math.Sin((time / swayTime * 2 * Math.PI) + phase)), Y + y);
                    visual.Opacity = opacity;
                };
            }

            return update;
        }

        private static double GetEdgeFade(double position, double length)
        {
            return Math.Clamp(Math.Min(position, length - position) / (length * 0.12), 0, 1);
        }
    }

    /// <summary>
    /// A short film. Source has all of its frames, in rows from left to right.
    /// </summary>
    public class StartMenuSceneFilm : StartMenuSceneLayer
    {
        public int Columns { get; set; } = 1;

        public int Rows { get; set; } = 1;

        public double FramesPerSecond { get; set; } = 8;

        public override Action<double> Create(ContainerVisual parent)
        {
            // Each frame fades into the next one, so that a few of them are enough
            ImageBrush current = AddFrame(parent, out _);
            ImageBrush next = AddFrame(parent, out DrawingVisual nextVisual);
            int count = Columns * Rows;
            int shown = -1;

            return time =>
            {
                double position = Wrap(time * FramesPerSecond, count);
                int frame = Math.Min((int)position, count - 1);

                if (frame != shown)
                {
                    shown = frame;
                    current.Viewbox = GetViewbox(frame);
                    next.Viewbox = GetViewbox((frame + 1) % count);
                }

                nextVisual.Opacity = position - frame;
            };
        }

        private ImageBrush AddFrame(ContainerVisual parent, out DrawingVisual visual)
        {
            ImageBrush brush = new ImageBrush(Source) { Stretch = Stretch.Fill, Viewbox = GetViewbox(0) };
            visual = new DrawingVisual();

            using (DrawingContext context = visual.RenderOpen())
            {
                context.DrawRectangle(brush, null, new Rect(X, Y, Width, Height));
            }

            parent.Children.Add(visual);
            return brush;
        }

        private Rect GetViewbox(int frame)
        {
            return new Rect((double)(frame % Columns) / Columns, (double)(frame / Columns) / Rows, 1.0 / Columns, 1.0 / Rows);
        }
    }

    /// <summary>
    /// A ship that cloaks and comes back. A band of cells goes across it, with the ship on one side and next to nothing on the other.
    /// </summary>
    public class StartMenuSceneCloak : StartMenuSceneLayer
    {
        private const double Band = 0.2;

        /// <summary>
        /// The cells of the cloak, in the shape of the ship.
        /// </summary>
        public ImageSource Cells { get; set; }

        /// <summary>
        /// The seconds until it cloaks, how long that takes, how long it is gone, and how long it stays after it came back.
        /// </summary>
        public double Before { get; set; } = 1.5;

        public double Sweep { get; set; } = 2.2;

        public double Hidden { get; set; } = 2.5;

        public double After { get; set; } = 4;

        /// <summary>
        /// How much of the ship can still be seen when it is cloaked.
        /// </summary>
        public double HiddenOpacity { get; set; } = 0.08;

        public override Action<double> Create(ContainerVisual parent)
        {
            Color hidden = Color.FromScRgb((float)HiddenOpacity, 0, 0, 0);
            GradientStop shipStart = new GradientStop(Colors.Black, 0);
            GradientStop shipEnd = new GradientStop(hidden, 0);
            GradientStop cellsStart = new GradientStop(Colors.Transparent, 0);
            GradientStop cellsMiddle = new GradientStop(Colors.Black, 0);
            GradientStop cellsEnd = new GradientStop(Colors.Transparent, 0);
            LinearGradientBrush shipMask = CreateMask(shipStart, shipEnd);
            LinearGradientBrush cellsMask = CreateMask(cellsStart, cellsMiddle, cellsEnd);
            DrawingVisual ship = AddImage(parent, Source);
            DrawingVisual cells = AddImage(parent, Cells);

            return time =>
            {
                double visiblePart = GetVisiblePart(Wrap(time, Before + Sweep + Hidden + Sweep + After));
                bool isSweeping = visiblePart > 0 && visiblePart < 1;

                // The masks are a lot of work for the graphics card, and only do something during a sweep
                ship.OpacityMask = isSweeping ? shipMask : null;
                ship.Opacity = isSweeping || visiblePart == 1 ? 1 : HiddenOpacity;
                cells.OpacityMask = isSweeping ? cellsMask : null;
                cells.Opacity = isSweeping ? 1 : 0;

                if (!isSweeping)
                {
                    return;
                }

                double front = (visiblePart * (1 + (4 * Band))) - (2 * Band);
                shipStart.Offset = front - (Band / 3);
                shipEnd.Offset = front + (Band / 3);
                cellsStart.Offset = front - (Band / 2);
                cellsMiddle.Offset = front;
                cellsEnd.Offset = front + Band;
            };
        }

        private double GetVisiblePart(double time)
        {
            time -= Before;

            if (time < Sweep)
            {
                return 1 - Math.Clamp(time / Sweep, 0, 1);
            }

            return Math.Clamp((time - Sweep - Hidden) / Sweep, 0, 1);
        }

        private static LinearGradientBrush CreateMask(params GradientStop[] stops)
        {
            return new LinearGradientBrush(new GradientStopCollection(stops), new Point(0, 0), new Point(1, 0));
        }

        private DrawingVisual AddImage(ContainerVisual parent, ImageSource source)
        {
            DrawingVisual visual = new DrawingVisual();

            using (DrawingContext context = visual.RenderOpen())
            {
                context.DrawImage(source, new Rect(X, Y, Width, Height));
            }

            parent.Children.Add(visual);
            return visual;
        }
    }
}
