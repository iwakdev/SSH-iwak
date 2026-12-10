using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using iwakssh.Helpers;
using iwakssh.Models;
using iwakssh.ViewModels;
using iwakssh.Views;
using Wpf.Ui.Controls;

namespace iwakssh;

public partial class MainWindow : FluentWindow
{
    private readonly MainViewModel _viewModel;
    private Point _targetCursorNorm = new(0.25, 0.2);
    private Point _currentCursorNorm = new(0.25, 0.2);
    private bool _specularRenderSubscribed;

    public MainWindow()
    {
        InitializeComponent();

        _viewModel = new MainViewModel();
        DataContext = _viewModel;

        _viewModel.ActiveDocumentChanged += OnActiveDocumentChanged;
        _viewModel.TerminalScrollRequested += OnTerminalScrollRequested;
        _viewModel.NavigationTransitionRequested += OnNavigationTransitionRequested;
        _viewModel.DynamicIslandMorphed += OnDynamicIslandMorphed;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;

        if (_viewModel.SelectedTab != null)
        {
            TerminalRichTextBox.Document = _viewModel.SelectedTab.Document;
        }

        Loaded += (_, _) =>
        {
            UpdateThemeOverlays(_viewModel.ThemeVariant);
            MoveSidebarLens(_viewModel.ActiveNav, animate: false);
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
            {
                MoveSidebarLens(_viewModel.ActiveNav, animate: false);
                MoveTabLensToSelected(animate: false);
            });
            StartMeshGradientLoop();
            PlayStartupSpringEntrance();
            CommandInputBox.Focus();
        };

        Closed += (_, _) =>
        {
            if (_specularRenderSubscribed)
            {
                CompositionTarget.Rendering -= OnSpecularRenderFrame;
            }
            _viewModel.Dispose();
        };
    }

    private void PlayStartupSpringEntrance()
    {
        WindowRootScale.ScaleX = 0.94;
        WindowRootScale.ScaleY = 0.94;
        OuterWindowBorder.Opacity = 0.0;

        var fadeIn = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(260))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Timeline.SetDesiredFrameRate(fadeIn, 60);
        OuterWindowBorder.BeginAnimation(OpacityProperty, fadeIn);

        SpringEngine.Animate(WindowRootScale, ScaleTransform.ScaleXProperty, 1.0, stiffness: 260, dampingRatio: 0.66);
        SpringEngine.Animate(WindowRootScale, ScaleTransform.ScaleYProperty, 1.0, stiffness: 260, dampingRatio: 0.66);
    }

    private void StartMeshGradientLoop()
    {
        var sb = new Storyboard { RepeatBehavior = RepeatBehavior.Forever, AutoReverse = true };
        Timeline.SetDesiredFrameRate(sb, 60);

        AddMeshOrbAnim(sb, MeshOrb1Transform, TranslateTransform.XProperty, 0, 95, 11);
        AddMeshOrbAnim(sb, MeshOrb1Transform, TranslateTransform.YProperty, 0, 55, 14);
        AddMeshOrbAnim(sb, MeshOrb2Transform, TranslateTransform.XProperty, 0, -110, 13);
        AddMeshOrbAnim(sb, MeshOrb2Transform, TranslateTransform.YProperty, 0, 75, 10);
        AddMeshOrbAnim(sb, MeshOrb3Transform, TranslateTransform.XProperty, 0, 80, 15);
        AddMeshOrbAnim(sb, MeshOrb3Transform, TranslateTransform.YProperty, 0, -65, 12);

        sb.Begin();
    }

    private static void AddMeshOrbAnim(
        Storyboard sb,
        DependencyObject target,
        DependencyProperty prop,
        double from,
        double to,
        double seconds)
    {
        var anim = new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds))
        {
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        Storyboard.SetTarget(anim, target);
        Storyboard.SetTargetProperty(anim, new PropertyPath(prop));
        sb.Children.Add(anim);
    }

    private void OuterWindow_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        double w = Math.Max(1, OuterWindowBorder.ActualWidth);
        double h = Math.Max(1, OuterWindowBorder.ActualHeight);
        var pos = e.GetPosition(OuterWindowBorder);

        _targetCursorNorm = new Point(
            Math.Clamp(pos.X / w, 0.0, 1.0),
            Math.Clamp(pos.Y / h, 0.0, 1.0));

        if (!_specularRenderSubscribed)
        {
            _specularRenderSubscribed = true;
            CompositionTarget.Rendering += OnSpecularRenderFrame;
        }
    }

    private void OnSpecularRenderFrame(object? sender, EventArgs e)
    {
        double dx = _targetCursorNorm.X - _currentCursorNorm.X;
        double dy = _targetCursorNorm.Y - _currentCursorNorm.Y;

        if (Math.Abs(dx) < 0.001 && Math.Abs(dy) < 0.001)
        {
            _currentCursorNorm = _targetCursorNorm;
            CompositionTarget.Rendering -= OnSpecularRenderFrame;
            _specularRenderSubscribed = false;
            return;
        }

        _currentCursorNorm = new Point(
            _currentCursorNorm.X + dx * 0.16,
            _currentCursorNorm.Y + dy * 0.16);

        SpecularHighlightBrush.Center = _currentCursorNorm;
        SpecularHighlightBrush.GradientOrigin = _currentCursorNorm;

        if (_viewModel.ThemeVariant == AppThemeVariant.BubbleOil &&
            BubbleOilFilmOverlay.Fill is LinearGradientBrush oilBrush)
        {
            oilBrush.StartPoint = new Point(_currentCursorNorm.X * 0.65, _currentCursorNorm.Y * 0.65);
            oilBrush.EndPoint = new Point(1.0 - _currentCursorNorm.X * 0.45, 1.0 - _currentCursorNorm.Y * 0.45);
        }

        if (OuterWindowBorder.BorderBrush is LinearGradientBrush rimBrush && !rimBrush.IsFrozen)
        {
            rimBrush.StartPoint = new Point(_currentCursorNorm.X * 0.5, _currentCursorNorm.Y * 0.5);
            rimBrush.EndPoint = new Point(1.0 - _currentCursorNorm.X * 0.4, 1.0 - _currentCursorNorm.Y * 0.4);
        }
    }

    private void MoveSidebarLens(NavSection section, bool animate)
    {
        FrameworkElement? targetBtn = section switch
        {
            NavSection.Connections => NavConnectionsBtn,
            NavSection.Monitor => NavMonitorBtn,
            NavSection.History => NavHistoryBtn,
            NavSection.Settings => NavSettingsBtn,
            NavSection.About => NavAboutBtn,
            _ => NavConnectionsBtn
        };

        if (targetBtn == null || !SidebarNavStack.IsLoaded)
            return;

        double targetY = targetBtn.TransformToAncestor(SidebarNavStack).Transform(new Point(0, 0)).Y;

        if (!animate)
        {
            SidebarLensTranslate.Y = targetY;
            SidebarLensScale.ScaleX = 1.0;
            SidebarLensScale.ScaleY = 1.0;
            return;
        }

        // Gliding Liquid Glass Lens: smoothly travels with spring momentum and swells during transit!
        SpringEngine.Animate(SidebarLensTranslate, TranslateTransform.YProperty, targetY, stiffness: 290, dampingRatio: 0.64);
        SidebarLensScale.ScaleX = 1.05;
        SidebarLensScale.ScaleY = 1.15;
        SpringEngine.Animate(SidebarLensScale, ScaleTransform.ScaleXProperty, 1.0, stiffness: 320, dampingRatio: 0.58);
        SpringEngine.Animate(SidebarLensScale, ScaleTransform.ScaleYProperty, 1.0, stiffness: 320, dampingRatio: 0.58);
    }

    private void MoveTabLensToSelected(bool animate)
    {
        if (_viewModel.SelectedTab == null || !TabsItemsControl.IsLoaded)
        {
            TabActiveLens.Visibility = Visibility.Collapsed;
            return;
        }

        int index = _viewModel.Tabs.IndexOf(_viewModel.SelectedTab);
        if (index < 0)
        {
            TabActiveLens.Visibility = Visibility.Collapsed;
            return;
        }

        TabsItemsControl.UpdateLayout();
        if (TabsItemsControl.ItemContainerGenerator.ContainerFromIndex(index) is not ContentPresenter presenter)
            return;

        var pill = FindVisualChildren<Border>(presenter).FirstOrDefault(b => b.Name == "TabPill");
        if (pill == null || pill.ActualWidth <= 0)
            return;

        TabActiveLens.Visibility = Visibility.Visible;
        double targetX = pill.TransformToAncestor(TabsContainerGrid).Transform(new Point(0, 0)).X;
        double targetWidth = pill.ActualWidth;

        if (!animate)
        {
            TabLensTranslate.X = targetX;
            TabActiveLens.Width = targetWidth;
            TabLensScale.ScaleX = 1.0;
            TabLensScale.ScaleY = 1.0;
            return;
        }

        // Liquid capsule glides horizontally and morphs width smoothly like Apple's toolbar lens.
        SpringEngine.Animate(TabLensTranslate, TranslateTransform.XProperty, targetX, stiffness: 300, dampingRatio: 0.64);
        SpringEngine.Animate(TabActiveLens, WidthProperty, targetWidth, stiffness: 300, dampingRatio: 0.68);
        TabLensScale.ScaleX = 1.08;
        TabLensScale.ScaleY = 1.09;
        SpringEngine.Animate(TabLensScale, ScaleTransform.ScaleXProperty, 1.0, stiffness: 340, dampingRatio: 0.56);
        SpringEngine.Animate(TabLensScale, ScaleTransform.ScaleYProperty, 1.0, stiffness: 340, dampingRatio: 0.56);
    }

    private void OnNavigationTransitionRequested(NavSection section)
    {
        MoveSidebarLens(section, animate: true);

        PageSlideTransform.Y = 16;
        PageScaleTransform.ScaleX = 0.982;
        PageScaleTransform.ScaleY = 0.982;
        PageTransitionContainer.Opacity = 0.4;

        var fade = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Timeline.SetDesiredFrameRate(fade, 60);
        PageTransitionContainer.BeginAnimation(OpacityProperty, fade, HandoffBehavior.SnapshotAndReplace);

        SpringEngine.Animate(PageSlideTransform, TranslateTransform.YProperty, 0.0, stiffness: 310, dampingRatio: 0.68);
        SpringEngine.Animate(PageScaleTransform, ScaleTransform.ScaleXProperty, 1.0, stiffness: 310, dampingRatio: 0.68);
        SpringEngine.Animate(PageScaleTransform, ScaleTransform.ScaleYProperty, 1.0, stiffness: 310, dampingRatio: 0.68);
    }

    private void OnDynamicIslandMorphed(bool expanded)
    {
        double targetWidth = expanded ? 272.0 : 188.0;
        double targetGlow = expanded ? 0.58 : (_viewModel.ThemeVariant == AppThemeVariant.ClearAcrylic ? 0.14 : 0.24);

        SpringEngine.Animate(DynamicIslandPill, WidthProperty, targetWidth, stiffness: 290, dampingRatio: 0.62);

        var glowAnim = new DoubleAnimation(targetGlow, TimeSpan.FromMilliseconds(260))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Timeline.SetDesiredFrameRate(glowAnim, 60);
        AmbientGlowBorder.BeginAnimation(OpacityProperty, glowAnim, HandoffBehavior.SnapshotAndReplace);

        IslandScaleTransform.ScaleX = expanded ? 1.05 : 0.96;
        IslandScaleTransform.ScaleY = expanded ? 1.09 : 0.96;
        SpringEngine.Animate(IslandScaleTransform, ScaleTransform.ScaleXProperty, 1.0, stiffness: 340, dampingRatio: 0.56);
        SpringEngine.Animate(IslandScaleTransform, ScaleTransform.ScaleYProperty, 1.0, stiffness: 340, dampingRatio: 0.56);
    }

    private void DynamicIsland_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        var t = _viewModel.Telemetry;
        _viewModel.ShowIslandActivity(
            $"CPU {t.CpuPercent:0.0}% • RAM {t.MemoryPercent:0.0}%",
            $"{_viewModel.SelectedTab?.HostPortDisplay ?? "Local"}",
            "#38BDF8",
            3.2);
    }

    private void CycleThemeButton_Click(object sender, RoutedEventArgs e)
    {
        var next = _viewModel.ThemeVariant switch
        {
            AppThemeVariant.LiquidGlass => AppThemeVariant.ClearAcrylic,
            AppThemeVariant.ClearAcrylic => AppThemeVariant.RedAcrylic,
            AppThemeVariant.RedAcrylic => AppThemeVariant.BubbleOil,
            AppThemeVariant.BubbleOil => AppThemeVariant.FrostedDark,
            AppThemeVariant.FrostedDark => AppThemeVariant.FrostedLight,
            _ => AppThemeVariant.LiquidGlass
        };
        _viewModel.SelectThemeCommand.Execute(next);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.ThemeVariant))
        {
            UpdateThemeOverlays(_viewModel.ThemeVariant);
        }
        else if (e.PropertyName is nameof(MainViewModel.SelectedTab) or nameof(MainViewModel.ConnectionCount))
        {
            _ = Dispatcher.BeginInvoke(() => MoveTabLensToSelected(animate: true));
        }
    }

    private void UpdateThemeOverlays(AppThemeVariant variant)
    {
        Background = Brushes.Transparent;

        // Toggle DWM system backdrop directly via Win32 DwmSetWindowAttribute instead of
        // mutating FluentWindow.WindowBackdropType (which recreates WindowChrome and throws inside Loaded).
        if (variant == AppThemeVariant.BubbleOil)
        {
            DwmGlassHelper.ApplyUnblurredTransparentGlass(this);
        }
        else
        {
            DwmGlassHelper.RestoreAcrylicBackdrop(this);
        }

        var defaultTerminalBrush = (Brush)FindResource("TerminalSurfaceBrush");
        var clearTerminalBrush = (Brush)FindResource("ClearTerminalSurfaceBrush");
        var redTerminalBrush = (Brush)FindResource("RedTerminalSurfaceBrush");
        var bubbleTerminalBrush = (Brush)FindResource("BubbleTerminalSurfaceBrush");

        // Reset Mesh Orb palette to default indigo-cyan-violet unless RedAcrylic is active.
        if (variant == AppThemeVariant.RedAcrylic)
        {
            MeshOrb1Stop1.Color = (Color)ColorConverter.ConvertFromString("#77FB7185");
            MeshOrb1Stop2.Color = (Color)ColorConverter.ConvertFromString("#33E11D48");
            MeshOrb2Stop1.Color = (Color)ColorConverter.ConvertFromString("#66F43F5E");
            MeshOrb2Stop2.Color = (Color)ColorConverter.ConvertFromString("#28F97316");
            MeshOrb3Stop1.Color = (Color)ColorConverter.ConvertFromString("#55BE123C");
            MeshOrb3Stop2.Color = (Color)ColorConverter.ConvertFromString("#24881337");
        }
        else
        {
            MeshOrb1Stop1.Color = (Color)ColorConverter.ConvertFromString("#66818CF8");
            MeshOrb1Stop2.Color = (Color)ColorConverter.ConvertFromString("#2238BDF8");
            MeshOrb2Stop1.Color = (Color)ColorConverter.ConvertFromString("#55C084FC");
            MeshOrb2Stop2.Color = (Color)ColorConverter.ConvertFromString("#22EC4899");
            MeshOrb3Stop1.Color = (Color)ColorConverter.ConvertFromString("#5006B6D4");
            MeshOrb3Stop2.Color = (Color)ColorConverter.ConvertFromString("#1E4F46E5");
        }

        BubbleOilFilmOverlay.Visibility = variant == AppThemeVariant.BubbleOil
            ? Visibility.Visible
            : Visibility.Collapsed;

        switch (variant)
        {
            case AppThemeVariant.LiquidGlass:
                SidebarPanel.Background = (Brush)FindResource("LiquidSidebarGlassGradient");
                MainAreaPanel.Background = (Brush)FindResource("LiquidMainAreaGlassGradient");
                TerminalContainerBorder.Background = defaultTerminalBrush;
                OuterWindowBorder.BorderBrush = RefractionRimBrush;
                MeshOrbsCanvas.Opacity = 0.72;
                SpecularOverlayRect.Opacity = 0.55;
                AmbientGlowBorder.Opacity = 0.24;
                break;

            case AppThemeVariant.ClearAcrylic:
                SidebarPanel.Background = (Brush)FindResource("ClearSidebarGlassGradient");
                MainAreaPanel.Background = (Brush)FindResource("ClearMainAreaGlassGradient");
                TerminalContainerBorder.Background = clearTerminalBrush;
                OuterWindowBorder.BorderBrush = RefractionRimBrush;
                MeshOrbsCanvas.Opacity = 0.14;
                SpecularOverlayRect.Opacity = 0.32;
                AmbientGlowBorder.Opacity = 0.14;
                break;

            case AppThemeVariant.RedAcrylic:
                SidebarPanel.Background = (Brush)FindResource("RedSidebarGlassGradient");
                MainAreaPanel.Background = (Brush)FindResource("RedMainAreaGlassGradient");
                TerminalContainerBorder.Background = redTerminalBrush;
                OuterWindowBorder.BorderBrush = (Brush)FindResource("RedRimBorderBrush");
                MeshOrbsCanvas.Opacity = 0.68;
                SpecularOverlayRect.Opacity = 0.45;
                AmbientGlowBorder.Opacity = 0.22;
                break;

            case AppThemeVariant.BubbleOil:
                SidebarPanel.Background = (Brush)FindResource("BubbleSidebarGlassGradient");
                MainAreaPanel.Background = (Brush)FindResource("BubbleMainAreaGlassGradient");
                TerminalContainerBorder.Background = bubbleTerminalBrush;
                OuterWindowBorder.BorderBrush = (Brush)FindResource("BubbleOilRimBrush");
                BubbleOilFilmOverlay.Fill = ((LinearGradientBrush)FindResource("BubbleOilFilmBrush")).Clone();
                MeshOrbsCanvas.Opacity = 0.0;
                SpecularOverlayRect.Opacity = 0.38;
                AmbientGlowBorder.Opacity = 0.28;
                break;

            case AppThemeVariant.FrostedDark:
                SidebarPanel.Background = (Brush)FindResource("SidebarGlassGradient");
                MainAreaPanel.Background = (Brush)FindResource("MainAreaGlassGradient");
                TerminalContainerBorder.Background = defaultTerminalBrush;
                OuterWindowBorder.BorderBrush = RefractionRimBrush;
                MeshOrbsCanvas.Opacity = 0.40;
                SpecularOverlayRect.Opacity = 0.22;
                AmbientGlowBorder.Opacity = 0.20;
                break;

            case AppThemeVariant.FrostedLight:
                SidebarPanel.Background = (Brush)FindResource("LightSidebarGlassGradient");
                MainAreaPanel.Background = (Brush)FindResource("LightMainAreaGlassGradient");
                TerminalContainerBorder.Background = defaultTerminalBrush;
                OuterWindowBorder.BorderBrush = RefractionRimBrush;
                MeshOrbsCanvas.Opacity = 0.48;
                SpecularOverlayRect.Opacity = 0.45;
                AmbientGlowBorder.Opacity = 0.22;
                break;
        }

        // Update quick badge label inside the sidebar theme cycle button.
        var badge = FindVisualChildren<System.Windows.Controls.TextBlock>(this).FirstOrDefault(tb => tb.Name == "ThemeBadgeText");
        if (badge != null)
        {
            badge.Text = variant switch
            {
                AppThemeVariant.LiquidGlass => "Liquid Glass",
                AppThemeVariant.ClearAcrylic => "Clear Acrylic",
                AppThemeVariant.RedAcrylic => "Red Acrylic",
                AppThemeVariant.BubbleOil => "Bubble Oil",
                AppThemeVariant.FrostedDark => "Frosted Dark",
                _ => "Frosted Light"
            };
        }
    }

    private void OnActiveDocumentChanged(SshTabSession session)
    {
        TerminalRichTextBox.Document = session.Document;
        TerminalRichTextBox.ScrollToEnd();
    }

    private void OnTerminalScrollRequested(SshTabSession session)
    {
        if (session == _viewModel.SelectedTab)
        {
            TerminalRichTextBox.ScrollToEnd();
        }
    }

    private void HeaderArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }

        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void TabPill_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement element && element.DataContext is SshTabSession session)
        {
            _viewModel.SelectTabCommand.Execute(session);
            MoveTabLensToSelected(animate: true);
            e.Handled = true;
        }
    }

    private async void NewConnectionButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ConnectionDialog(_viewModel.DefaultSshPort)
        {
            Owner = this
        };

        if (dialog.ShowDialog() == true && dialog.ResultProfile != null)
        {
            await _viewModel.AddAndConnectProfileAsync(dialog.ResultProfile, dialog.ConnectImmediately);
            _ = Dispatcher.BeginInvoke(() => MoveTabLensToSelected(animate: true));
            CommandInputBox.Focus();
        }
    }

    private async void SavedProfileCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: SshProfile profile })
        {
            var existing = _viewModel.Tabs.FirstOrDefault(t => t.Profile.Id == profile.Id);
            var tab = existing ?? _viewModel.OpenTab(profile, startAsConnectedDemo: false, select: true);
            _viewModel.SelectedTab = tab;
            _ = Dispatcher.BeginInvoke(() => MoveTabLensToSelected(animate: true));
            await tab.ConnectAsync();
        }
    }

    private async void EditSelectedTab_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SelectedTab == null)
            return;

        await EditProfileAsync(_viewModel.SelectedTab.Profile);
    }

    private async void EditSavedProfile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: SshProfile profile })
        {
            await EditProfileAsync(profile);
        }
    }

    private async Task EditProfileAsync(SshProfile profile)
    {
        var dialog = new ConnectionDialog(_viewModel.DefaultSshPort, profile)
        {
            Owner = this
        };

        if (dialog.ShowDialog() == true && dialog.ResultProfile != null)
        {
            await _viewModel.AddAndConnectProfileAsync(dialog.ResultProfile, dialog.ConnectImmediately);
            _ = Dispatcher.BeginInvoke(() => MoveTabLensToSelected(animate: true));
            CommandInputBox.Focus();
        }
    }

    private async void CommandInputBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_viewModel.SelectedTab == null)
            return;

        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await _viewModel.SendCommandCommand.ExecuteAsync(null);
        }
        else if (e.Key == Key.Up)
        {
            e.Handled = true;
            _viewModel.SelectedTab.RecallPreviousCommand();
            CommandInputBox.CaretIndex = CommandInputBox.Text.Length;
        }
        else if (e.Key == Key.Down)
        {
            e.Handled = true;
            _viewModel.SelectedTab.RecallNextCommand();
            CommandInputBox.CaretIndex = CommandInputBox.Text.Length;
        }
        else if (e.Key == Key.C && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            e.Handled = true;
            await _viewModel.SelectedTab.SendCtrlCAsync();
        }
    }

    private async void TerminalRichTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.C && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            if (TerminalRichTextBox.Selection.IsEmpty && _viewModel.SelectedTab != null)
            {
                e.Handled = true;
                await _viewModel.SelectedTab.SendCtrlCAsync();
            }
            return;
        }

        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
        {
            CommandInputBox.Focus();
        }
    }

    private void CopyButton_Click(object sender, RoutedEventArgs e)
    {
        string text = !TerminalRichTextBox.Selection.IsEmpty
            ? TerminalRichTextBox.Selection.Text
            : new System.Windows.Documents.TextRange(
                TerminalRichTextBox.Document.ContentStart,
                TerminalRichTextBox.Document.ContentEnd).Text;

        if (!string.IsNullOrEmpty(text))
        {
            Clipboard.SetText(text);
            _viewModel.ShowIslandActivity("Copied", "Terminal text to clipboard", "#38BDF8", 2.0);
        }
    }

    private void PasteButton_Click(object sender, RoutedEventArgs e)
    {
        if (!Clipboard.ContainsText() || _viewModel.SelectedTab == null)
            return;

        _viewModel.SelectedTab.CommandInput += Clipboard.GetText().Replace("\r\n", " ").TrimEnd();
        CommandInputBox.Focus();
        CommandInputBox.CaretIndex = CommandInputBox.Text.Length;
    }

    private void FullscreenButton_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.IsFullscreen = !_viewModel.IsFullscreen;
        SidebarColumn.Width = _viewModel.IsFullscreen ? new GridLength(0) : new GridLength(234);
        WindowState = _viewModel.IsFullscreen ? WindowState.Maximized : WindowState.Normal;
    }

    private void MoreMenuButton_Click(object sender, RoutedEventArgs e)
    {
        if (MoreMenuButton.ContextMenu != null)
        {
            MoreMenuButton.ContextMenu.PlacementTarget = MoreMenuButton;
            MoreMenuButton.ContextMenu.IsOpen = true;
        }
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void MaximizeButton_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject root) where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T typed)
                yield return typed;

            foreach (var descendant in FindVisualChildren<T>(child))
                yield return descendant;
        }
    }
}
