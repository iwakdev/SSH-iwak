using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace iwakssh.Helpers;

/// <summary>
/// 60fps+ interruptible damped harmonic spring physics engine powered by CompositionTarget.Rendering.
/// Preserves momentum across rapid user interactions instead of restarting linear/easing curves.
/// </summary>
public static class SpringEngine
{
    private sealed class SpringTrack
    {
        public required DependencyObject Target;
        public required DependencyProperty Property;
        public double Current;
        public double TargetValue;
        public double Velocity;
        public double Stiffness;
        public double Damping;
        public double Threshold;
    }

    private static readonly Dictionary<(DependencyObject Target, DependencyProperty Property), SpringTrack> Tracks = new();
    private static bool _isRendering;
    private static DateTime _lastTick;

    public static void ConfigureHighRefreshAnimations()
    {
        Timeline.DesiredFrameRateProperty.OverrideMetadata(
            typeof(Timeline),
            new FrameworkPropertyMetadata { DefaultValue = 60 });
    }

    public static void Animate(
        DependencyObject target,
        DependencyProperty property,
        double toValue,
        double stiffness = 320.0,
        double dampingRatio = 0.68,
        double initialVelocity = 0.0,
        double threshold = 0.002)
    {
        // Cancel any lingering WPF Timeline animation on this property so CompositionTarget owns it cleanly.
        if (target is IAnimatable animatable)
        {
            animatable.BeginAnimation(property, null);
        }

        double current = Convert.ToDouble(target.GetValue(property));
        double criticalDamping = 2.0 * Math.Sqrt(stiffness);
        double damping = Math.Clamp(dampingRatio, 0.25, 1.5) * criticalDamping;

        var key = (target, property);
        if (Tracks.TryGetValue(key, out var existing))
        {
            // Keep current position & velocity for seamless mid-flight interruption!
            existing.TargetValue = toValue;
            existing.Stiffness = stiffness;
            existing.Damping = damping;
            existing.Threshold = threshold;
            if (Math.Abs(initialVelocity) > 0.001)
                existing.Velocity += initialVelocity;
        }
        else
        {
            Tracks[key] = new SpringTrack
            {
                Target = target,
                Property = property,
                Current = current,
                TargetValue = toValue,
                Velocity = initialVelocity,
                Stiffness = stiffness,
                Damping = damping,
                Threshold = threshold
            };
        }

        EnsureRendering();
    }

    private static void EnsureRendering()
    {
        if (_isRendering)
            return;

        _isRendering = true;
        _lastTick = DateTime.UtcNow;
        CompositionTarget.Rendering += OnRenderFrame;
    }

    private static void OnRenderFrame(object? sender, EventArgs e)
    {
        if (Tracks.Count == 0)
        {
            _isRendering = false;
            CompositionTarget.Rendering -= OnRenderFrame;
            return;
        }

        var now = DateTime.UtcNow;
        double dt = Math.Clamp((now - _lastTick).TotalSeconds, 0.001, 0.025);
        _lastTick = now;

        // Sub-step physics at <= 8ms for rock-solid spring stability even at high stiffness.
        int subSteps = dt > 0.01 ? 2 : 1;
        double stepDt = dt / subSteps;

        List<(DependencyObject, DependencyProperty)>? completed = null;

        foreach (var kvp in Tracks)
        {
            var track = kvp.Value;
            for (int s = 0; s < subSteps; s++)
            {
                double displacement = track.Current - track.TargetValue;
                double force = -track.Stiffness * displacement - track.Damping * track.Velocity;
                track.Velocity += force * stepDt;
                track.Current += track.Velocity * stepDt;
            }

            if (Math.Abs(track.Current - track.TargetValue) < track.Threshold &&
                Math.Abs(track.Velocity) < track.Threshold * 8.0)
            {
                track.Target.SetValue(track.Property, track.TargetValue);
                completed ??= [];
                completed.Add(kvp.Key);
            }
            else
            {
                track.Target.SetValue(track.Property, track.Current);
            }
        }

        if (completed != null)
        {
            foreach (var key in completed)
            {
                Tracks.Remove(key);
            }
        }
    }
}

/// <summary>
/// Attached behavior giving any Button/Border tactile Apple-style spring hover, squish on press, and elastic bounce on release.
/// </summary>
public static class SpringButtonBehavior
{
    public static readonly DependencyProperty IsEnabledProperty =
        DependencyProperty.RegisterAttached(
            "IsEnabled",
            typeof(bool),
            typeof(SpringButtonBehavior),
            new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject obj) => (bool)obj.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(DependencyObject obj, bool value) => obj.SetValue(IsEnabledProperty, value);

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
            return;

        if ((bool)e.NewValue)
        {
            element.Loaded += (_, _) => Attach(element);
            if (element.IsLoaded)
                Attach(element);
        }
    }

    private static void Attach(FrameworkElement element)
    {
        var scale = EnsureScaleTransform(element);
        element.RenderTransformOrigin = new Point(0.5, 0.5);

        element.MouseEnter -= OnMouseEnter;
        element.MouseLeave -= OnMouseLeave;
        element.PreviewMouseLeftButtonDown -= OnMouseDown;
        element.PreviewMouseLeftButtonUp -= OnMouseUp;

        element.MouseEnter += OnMouseEnter;
        element.MouseLeave += OnMouseLeave;
        element.PreviewMouseLeftButtonDown += OnMouseDown;
        element.PreviewMouseLeftButtonUp += OnMouseUp;

        void OnMouseEnter(object sender, MouseEventArgs args)
        {
            SpringEngine.Animate(scale, ScaleTransform.ScaleXProperty, 1.07, stiffness: 380, dampingRatio: 0.62);
            SpringEngine.Animate(scale, ScaleTransform.ScaleYProperty, 1.07, stiffness: 380, dampingRatio: 0.62);
        }

        void OnMouseLeave(object sender, MouseEventArgs args)
        {
            SpringEngine.Animate(scale, ScaleTransform.ScaleXProperty, 1.0, stiffness: 300, dampingRatio: 0.68);
            SpringEngine.Animate(scale, ScaleTransform.ScaleYProperty, 1.0, stiffness: 300, dampingRatio: 0.68);
        }

        void OnMouseDown(object sender, MouseButtonEventArgs args)
        {
            SpringEngine.Animate(scale, ScaleTransform.ScaleXProperty, 0.90, stiffness: 520, dampingRatio: 0.72);
            SpringEngine.Animate(scale, ScaleTransform.ScaleYProperty, 0.90, stiffness: 520, dampingRatio: 0.72);
        }

        void OnMouseUp(object sender, MouseButtonEventArgs args)
        {
            double target = element.IsMouseOver ? 1.07 : 1.0;
            SpringEngine.Animate(scale, ScaleTransform.ScaleXProperty, target, stiffness: 420, dampingRatio: 0.54, initialVelocity: 1.6);
            SpringEngine.Animate(scale, ScaleTransform.ScaleYProperty, target, stiffness: 420, dampingRatio: 0.54, initialVelocity: 1.6);
        }
    }

    private static ScaleTransform EnsureScaleTransform(FrameworkElement element)
    {
        if (element.RenderTransform is ScaleTransform s)
            return s;

        if (element.RenderTransform is TransformGroup group)
        {
            var existing = group.Children.OfType<ScaleTransform>().FirstOrDefault();
            if (existing != null)
                return existing;
            var added = new ScaleTransform(1, 1);
            group.Children.Add(added);
            return added;
        }

        var created = new ScaleTransform(1, 1);
        element.RenderTransform = created;
        return created;
    }
}

/// <summary>
/// Attached behavior adding 60fps elastic rubber-banding bounce (translate + subtle stretch)
/// to ScrollViewers as well as ListBox, ListView, and RichTextBox internal ScrollViewers.
/// </summary>
public static class RubberBandScrollBehavior
{
    public static readonly DependencyProperty IsEnabledProperty =
        DependencyProperty.RegisterAttached(
            "IsEnabled",
            typeof(bool),
            typeof(RubberBandScrollBehavior),
            new PropertyMetadata(false, OnIsEnabledChanged));

    private static readonly DependencyProperty StateProperty =
        DependencyProperty.RegisterAttached(
            "State",
            typeof(RubberBandState),
            typeof(RubberBandScrollBehavior));

    public static bool GetIsEnabled(DependencyObject obj) => (bool)obj.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(DependencyObject obj, bool value) => obj.SetValue(IsEnabledProperty, value);

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement host)
            return;

        if ((bool)e.NewValue)
        {
            var state = new RubberBandState(host);
            host.SetValue(StateProperty, state);
            host.Loaded += (_, _) => state.Attach();
            if (host.IsLoaded)
                state.Attach();
        }
        else
        {
            if (host.GetValue(StateProperty) is RubberBandState oldState)
                oldState.Detach();
            host.ClearValue(StateProperty);
        }
    }

    private sealed class RubberBandState
    {
        private readonly FrameworkElement _host;
        private ScrollViewer? _scrollViewer;
        private UIElement? _targetVisual;
        private TranslateTransform? _translate;
        private ScaleTransform? _scale;
        private double _offset;
        private double _velocity;
        private bool _isRendering;
        private bool _isAttached;
        private DateTime _lastTick;

        public RubberBandState(FrameworkElement host)
        {
            _host = host;
        }

        public void Attach()
        {
            if (_isAttached)
                return;

            _scrollViewer = _host as ScrollViewer ?? FindVisualChild<ScrollViewer>(_host);
            if (_scrollViewer == null)
                return;

            _isAttached = true;

            // For ScrollViewer directly, animate its Content; for RichTextBox/ListBox, animate the ScrollContentPresenter.
            _targetVisual = _host is ScrollViewer sv
                ? sv.Content as UIElement ?? _scrollViewer
                : FindVisualChild<ScrollContentPresenter>(_scrollViewer) ?? (UIElement)_scrollViewer;

            var group = new TransformGroup();
            _translate = new TranslateTransform(0, 0);
            _scale = new ScaleTransform(1, 1);
            group.Children.Add(_scale);
            group.Children.Add(_translate);

            if (_targetVisual is FrameworkElement fe)
            {
                fe.RenderTransformOrigin = new Point(0.5, 0.5);
            }
            _targetVisual.RenderTransform = group;

            _host.PreviewMouseWheel += OnPreviewMouseWheel;
            _scrollViewer.ManipulationBoundaryFeedback += OnManipulationBoundaryFeedback;
            _host.Unloaded += (_, _) => StopRendering();
        }

        public void Detach()
        {
            _host.PreviewMouseWheel -= OnPreviewMouseWheel;
            if (_scrollViewer != null)
                _scrollViewer.ManipulationBoundaryFeedback -= OnManipulationBoundaryFeedback;
            StopRendering();
            _isAttached = false;
        }

        private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (_scrollViewer == null || _translate == null)
                return;

            bool atTop = _scrollViewer.VerticalOffset <= 0.5 && e.Delta > 0;
            bool atBottom = _scrollViewer.VerticalOffset >= _scrollViewer.ScrollableHeight - 0.5 && e.Delta < 0;

            if (!atTop && !atBottom && Math.Abs(_offset) < 0.25)
                return;

            double deltaSteps = e.Delta / 120.0;
            double resistance = 1.0 / (1.0 + Math.Abs(_offset) / 36.0);
            double impulse = deltaSteps * 26.0 * resistance;

            _offset = Math.Clamp(_offset + impulse, -68.0, 68.0);
            _velocity += deltaSteps * 185.0 * resistance;

            ApplyTransforms();
            EnsureRendering();
        }

        private void OnManipulationBoundaryFeedback(object? sender, ManipulationBoundaryFeedbackEventArgs e)
        {
            if (_translate == null)
                return;

            double deltaY = e.BoundaryFeedback.Translation.Y;
            if (Math.Abs(deltaY) > 0.01)
            {
                double resistance = 1.0 / (1.0 + Math.Abs(_offset) / 40.0);
                _offset = Math.Clamp(_offset + deltaY * 0.45 * resistance, -68.0, 68.0);
                ApplyTransforms();
                e.Handled = true;
                EnsureRendering();
            }
        }

        private void ApplyTransforms()
        {
            if (_translate == null || _scale == null)
                return;

            _translate.Y = _offset;
            if (_targetVisual is FrameworkElement fe)
            {
                fe.RenderTransformOrigin = _offset >= 0 ? new Point(0.5, 0.0) : new Point(0.5, 1.0);
            }
            // Subtle iOS-like vertical stretch when pulled at boundary.
            double stretch = 1.0 + Math.Min(0.035, Math.Abs(_offset) / 1400.0);
            _scale.ScaleY = stretch;
        }

        private void EnsureRendering()
        {
            if (_isRendering)
                return;

            _isRendering = true;
            _lastTick = DateTime.UtcNow;
            CompositionTarget.Rendering += OnRenderFrame;
        }

        private void StopRendering()
        {
            if (!_isRendering)
                return;

            _isRendering = false;
            CompositionTarget.Rendering -= OnRenderFrame;
        }

        private void OnRenderFrame(object? sender, EventArgs e)
        {
            if (_translate == null || _scale == null)
            {
                StopRendering();
                return;
            }

            var now = DateTime.UtcNow;
            double dt = Math.Clamp((now - _lastTick).TotalSeconds, 0.001, 0.025);
            _lastTick = now;

            // Elastic spring with slight underdamped bounce (dampingRatio ~ 0.62)
            const double stiffness = 195.0;
            const double damping = 17.5;

            double force = -stiffness * _offset - damping * _velocity;
            _velocity += force * dt;
            _offset += _velocity * dt;

            if (Math.Abs(_offset) < 0.15 && Math.Abs(_velocity) < 1.4)
            {
                _offset = 0;
                _velocity = 0;
                _translate.Y = 0;
                _scale.ScaleY = 1.0;
                StopRendering();
                return;
            }

            ApplyTransforms();
        }

        private static T? FindVisualChild<T>(DependencyObject root) where T : DependencyObject
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T typed)
                    return typed;
                var nested = FindVisualChild<T>(child);
                if (nested != null)
                    return nested;
            }
            return null;
        }
    }
}
