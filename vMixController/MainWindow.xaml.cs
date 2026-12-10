using GalaSoft.MvvmLight.Ioc;
using GalaSoft.MvvmLight.Messaging;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using vMixController.Classes;
using vMixController.Controls;
using vMixController.Extensions;
using vMixController.Messages;
using vMixController.ViewModel;
using vMixControllerSkin.Localization;

namespace vMixController
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        bool _loading = false;

        private bool _isCanvasPanning;
        private Point _canvasPanStart;
        private Matrix _canvasPanStartMatrix;
        private const double CanvasZoomMin = 0.1;
        private const double CanvasZoomMax = 10.0;
        MatrixTransform _canvasTransform = new MatrixTransform();

        // Touch long-press widget dragging fields (Issue #76 fix + touch enhancements)
        private vMixControlContainerDummy _touchWidget;
        private TouchDevice _touchDevice;
        private Point _touchStartPoint;
        private Point _lastDragPoint;
        private bool _widgetDragActive;
        private DispatcherTimer _longPressTimer;
        private const int LongPressDurationMs = 800;
        private const double MoveCancelThresholdPx = 10;
        private const double DragScaleFactor = 1.1;
        private const int DragAnimationDurationMs = 150;
        // Touch canvas pan/zoom fields (2026-08-27; mirrors the LayoutGrid_PreviewMouse* pan/zoom behaviour)
        private bool _touchPanActive;
        private Point _touchPanStart;
        private Matrix _touchPanStartMatrix;
        private bool _touchCanvasManipActive;
        private Point _touchCanvasStart1;
        private Point _touchCanvasStart2;
        private double _touchCanvasStartDistance;
        private Matrix _touchCanvasStartMatrix;
        private const double TwoFingerThreshold = 30.0;
        // All currently active touch points, in down order. WPF exposes no Touch.TouchDevices collection, so we track it ourselves.
        // List rather than Dictionary: keeps insertion order stable so points[0]/[1] do not swap during zoom maths.
        private readonly System.Collections.Generic.List<TouchDevice> _activeTouchDevices = new System.Collections.Generic.List<TouchDevice>();
        /// <summary>
        /// Initializes a new instance of the MainWindow class.
        /// </summary>
        public MainWindow()
        {
            InitializeComponent();
            Closing += (s, e) =>
            {
                Ookii.Dialogs.Wpf.TaskDialog dialog = new Ookii.Dialogs.Wpf.TaskDialog();
                dialog.Buttons.Add(new Ookii.Dialogs.Wpf.TaskDialogButton(Ookii.Dialogs.Wpf.ButtonType.Yes));
                dialog.Buttons.Add(new Ookii.Dialogs.Wpf.TaskDialogButton(Ookii.Dialogs.Wpf.ButtonType.No));
                dialog.WindowTitle = LocalizationManager.Instance["Dialog.ExitConfirmation.Title"];
                dialog.MainIcon = Ookii.Dialogs.Wpf.TaskDialogIcon.Warning;
                dialog.MainInstruction = LocalizationManager.Instance["Dialog.ExitConfirmation.MainInstruction"];
                if (dialog.ShowDialog(this).ButtonType == Ookii.Dialogs.Wpf.ButtonType.No)
                {
                    e.Cancel = true;
                }
                else
                {
                    vMixController.Properties.Settings.Default.Save();
                    ViewModelLocator.Cleanup();
                    App.Current.Shutdown();
                }
            };

            Messenger.Default.Register<LoadingMessage>(this, (msg) =>
            {
                var fadein = (Storyboard)FindResource("StoryboardFadeIn");
                var fadeout = (Storyboard)FindResource("StoryboardFadeOut");

                if (msg.Loading && !_loading)
                {
                    fadein.Begin(Loading);
                    _loading = true;
                }
                else if (!msg.Loading && _loading)
                {
                    fadeout.Begin(Loading);
                    _loading = false;
                }
            });

            App.SplashScreen.Close();
        }

        private void Hyperlink_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri));
            e.Handled = true;
        }

        private void UpdateMatrix()
        {
            if (CanvasContent.RenderTransform is MatrixTransform mtx)
                _canvasTransform.Matrix = mtx.Matrix;
        }

        private void LayoutGrid_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Middle ||
                (e.ChangedButton == MouseButton.Left && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control))
            {
                if (!SimpleIoc.Default.GetInstance<MainViewModel>().WindowSettings.UseInfiniteCanvas) return;
                UpdateMatrix();


                _isCanvasPanning = true;

                var fadein = (Storyboard)FindResource("StoryboardFadeIn");
                fadein.Begin(MiniMapBorder);

                _canvasPanStart = e.GetPosition(LayoutGrid);
                _canvasPanStartMatrix = _canvasTransform?.Matrix ?? Matrix.Identity;
                LayoutGrid.CaptureMouse();
                Mouse.OverrideCursor = Cursors.Hand;
                CanvasContent.SetCurrentValue(Grid.RenderTransformProperty, _canvasTransform);
                e.Handled = true;
            }
        }

        private void LayoutGrid_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isCanvasPanning)
                return;

            var current = e.GetPosition(LayoutGrid);
            var delta = current - _canvasPanStart;

            var m = _canvasPanStartMatrix;
            m.Translate(delta.X, delta.Y);
            if (_canvasTransform != null)
                _canvasTransform.Matrix = m;
            CanvasContent.SetCurrentValue(Grid.RenderTransformProperty, _canvasTransform);
            ConnectionsOverlay?.RequestRender();
            e.Handled = true;
        }

        private void LayoutGrid_PreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isCanvasPanning)
                return;

            var fadeout = (Storyboard)FindResource("StoryboardFadeOut");
            fadeout.Begin(MiniMapBorder);

            if (e.ChangedButton == MouseButton.Middle || e.ChangedButton == MouseButton.Left)
            {
                _isCanvasPanning = false;
                if (LayoutGrid.IsMouseCaptured)
                    LayoutGrid.ReleaseMouseCapture();
                Mouse.OverrideCursor = null;
                e.Handled = true;
            }
        }

        private void LayoutGrid_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            // Keep Shift+Wheel behavior (horizontal scrolling) handled by the outer ScrollViewer.
            if ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift)
                return;

            // Touch pan/zoom in progress: ignore the mouse wheel
            // (pan recomputes from the matrix captured at press time while the wheel edits the live matrix; mixing both makes the view jump)
            if (_touchPanActive || _touchCanvasManipActive)
                return;

            if (_canvasTransform == null)
                return;

            if (!SimpleIoc.Default.GetInstance<MainViewModel>().WindowSettings.UseInfiniteCanvas ||
                !SimpleIoc.Default.GetInstance<MainViewModel>().IsHotkeysEnabled ||
                ((DependencyObject)sender).FindChild<WheelControlledScrollViewer>().Where(x => x.IsMouseOver).Count() > 0) return;

            var container = ((DependencyObject)sender).FindChild<vMixControlContainerDummy>().Where(x => x.IsMouseOver).FirstOrDefault();
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control &&
                 container != null)
            {
                if (e.Delta > 0)
                    container.ScaleUpCommand.Execute(container.Control);
                else
                    container.ScaleDownCommand.Execute(container.Control);
                e.Handled = true;
                return;
            }

            UpdateMatrix();

            var m = _canvasTransform.Matrix;
            var scale = m.M11;
            var zoomFactor = e.Delta > 0 ? 1.1 : (1.0 / 1.1);
            var newScale = scale * zoomFactor;

            if (newScale < CanvasZoomMin)
                zoomFactor = CanvasZoomMin / scale;
            else if (newScale > CanvasZoomMax)
                zoomFactor = CanvasZoomMax / scale;

            var p = e.GetPosition(LayoutGrid);
            m.ScaleAt(zoomFactor, zoomFactor, p.X, p.Y);
            _canvasTransform.Matrix = m;

            CanvasContent.SetCurrentValue(Grid.RenderTransformProperty, _canvasTransform);
            ConnectionsOverlay?.RequestRender();
            e.Handled = true;
        }

        private void ScrollViewer_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
        {
            var wheel = ((DependencyObject)sender).FindChild<WheelControlledScrollViewer>().Where(x => x.IsMouseOver);

            // Let the Layout canvas handle wheel zoom/pan; don't hijack the wheel for horizontal scrolling here.
            if (LayoutGrid != null && LayoutGrid.IsMouseOver && (Keyboard.Modifiers & ModifierKeys.Shift) != ModifierKeys.Shift &&
                (SimpleIoc.Default.GetInstance<MainViewModel>().WindowSettings.UseInfiniteCanvas && wheel.Count() == 0))
                return;

            foreach (var wheelControl in wheel)
            {
                var e2 = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
                {
                    RoutedEvent = UIElement.MouseWheelEvent
                };
                wheelControl.RaiseEvent(e2);
            }
            if (wheel.Count() > 0)
            {
                e.Handled = true;
                return;
            }


            var scrollViewer = (ScrollViewer)sender;

            if (scrollViewer == null || (scrollViewer.Tag is bool && (bool)scrollViewer.Tag))
                return;

            if (Keyboard.Modifiers != ModifierKeys.Shift && scrollViewer.ComputedVerticalScrollBarVisibility == Visibility.Visible)
                return;

            if (e.Delta < 0)
                scrollViewer.LineRight();
            else
                scrollViewer.LineLeft();

            e.Handled = true;
        }

        // ============== Touch long-press widget dragging (Issue #76 fix + touch enhancements) ==============
        // Strategy: MainScrollViewer.IsManipulationEnabled is False, so touches on buttons/widgets are not
        // swallowed by the manipulation system; widget drag and short-tap selection are handled directly by PreviewTouchDown/Move/Up.

        // Touch down: identify the widget and start the long-press timer
        private void MainScrollViewer_PreviewTouchDown(object sender, TouchEventArgs e)
        {
            // Deduplicate: WPF may re-raise PreviewTouchDown when capture changes (we call CaptureTouch below and
            // DraggableThumb also competes for capture); without dedup the list gains duplicates and the finger count inflates
            if (!_activeTouchDevices.Contains(e.TouchDevice))
            {
                _activeTouchDevices.Add(e.TouchDevice);
            }
            var points = GetActiveTouchPoints(LayoutGrid);

            // Second finger down while single-finger panning -> switch to pinch zoom (requires distance >= threshold; otherwise stay in pan)
            if (_touchPanActive && points.Count >= 2 && (points[1].Position - points[0].Position).Length >= TwoFingerThreshold)
            {
                _touchPanActive = false;
                StartTwoFingerZoom(points);
                return;
            }

            // Third and later fingers down during pinch mode: ignored
            if (_touchCanvasManipActive) return;

            if (!TryFindWidgetForTouch(e.OriginalSource, out var widget))
            {
                // Touch on an interactive control (button/slider) -> let the control handle it, do not start panning
                // (TryFindWidgetForTouch also returns false for these; without this check, tapping a button would pan the canvas)
                if (IsInteractiveElementForTouch(e.OriginalSource)) return;

                // A widget is being dragged -> do not start panning
                // (both states at once would make the pan branch return early on Up and skip the widget teardown)
                if (_widgetDragActive) return;

                // Empty space -> start single-finger pan (only when UseInfiniteCanvas is True, mirroring mouse panning)
                if (!SimpleIoc.Default.GetInstance<MainViewModel>().WindowSettings.UseInfiniteCanvas) return;
                _touchPanActive = true;
                _touchPanStart = e.GetTouchPoint(LayoutGrid).Position;
                UpdateMatrix();
                _touchPanStartMatrix = _canvasTransform?.Matrix ?? Matrix.Identity;
                return;
            }

            if (widget.Control.Locked) return;

            // Canvas pan/zoom in progress: do not take over widget dragging
            // (otherwise Move is intercepted by the pan branch and the widget stays enlarged without moving)
            if (_touchPanActive || _touchCanvasManipActive) return;

            _touchWidget = widget;
            _touchDevice = e.TouchDevice;
            _touchStartPoint = e.GetTouchPoint(CanvasContent).Position;
            StartLongPressTimer();
        }

        // Touch move: pinch zoom > single-finger pan > widget drag
        private void MainScrollViewer_PreviewTouchMove(object sender, TouchEventArgs e)
        {
            var points = GetActiveTouchPoints(LayoutGrid);

            // Pinch zoom mode: overrides the other handlers
            if (_touchCanvasManipActive)
            {
                UpdateTwoFingerZoom(points);
                return;
            }

            // Second finger added during single-finger pan -> switch to pinch zoom (requires distance >= threshold)
            if (_touchPanActive && points.Count >= 2 && (points[1].Position - points[0].Position).Length >= TwoFingerThreshold)
            {
                _touchPanActive = false;
                StartTwoFingerZoom(points);
                return;
            }

            // Single-finger pan
            if (_touchPanActive)
            {
                if (points.Count == 0) return;
                var current = points[0].Position;
                var delta = current - _touchPanStart;
                var m = _touchPanStartMatrix;
                m.Translate(delta.X, delta.Y);
                if (_canvasTransform != null)
                {
                    _canvasTransform.Matrix = m;
                    CanvasContent.SetCurrentValue(Grid.RenderTransformProperty, _canvasTransform);
                    ConnectionsOverlay?.RequestRender();
                }
                return;
            }

            // Widget drag path (unchanged)
            if (_touchWidget == null) return;
            var currentPoint = e.GetTouchPoint(CanvasContent).Position;

            if (_widgetDragActive)
            {
                _touchWidget.Control.Left += currentPoint.X - _lastDragPoint.X;
                _touchWidget.Control.Top += currentPoint.Y - _lastDragPoint.Y;
                _lastDragPoint = currentPoint;
            }
            else if ((currentPoint - _touchStartPoint).Length > MoveCancelThresholdPx)
            {
                StopLongPressTimer();
                ClearTouchState();
            }
        }

        // Touch up: finish pinch/single-finger pan or complete the widget operation
        private void MainScrollViewer_PreviewTouchUp(object sender, TouchEventArgs e)
        {
            _activeTouchDevices.Remove(e.TouchDevice);

            // Count the remaining touch points from the original list:
            // GetActiveTouchPoints returns at most 2, which undercounts with three fingers and
            // makes a pinch look like "1 finger left", degrading zoom into a single-finger pan halfway through
            var remainPoints = new System.Collections.Generic.List<Point>();
            // Iterate backwards so stale points can be removed in place (matching the self-healing in GetActiveTouchPoints)
            for (int i = _activeTouchDevices.Count - 1; i >= 0; i--)
            {
                var td = _activeTouchDevices[i];
                if (td.Id == e.TouchDevice.Id) continue;
                Point? pos = null;
                try
                {
                    var pt = td.GetTouchPoint(LayoutGrid);
                    if (pt != null) pos = pt.Position;
                }
                catch (System.Exception)
                {
                    // Touch point is stale (TouchUp lost / device recycled): remove it so the finger count does not inflate
                    _activeTouchDevices.RemoveAt(i);
                    continue;
                }
                if (pos.HasValue) remainPoints.Add(pos.Value);
            }

            // Only the finger that pressed the widget performs widget teardown;
            // if any other finger did, a widget still being dragged would be restored early and left in an intermediate state
            var isWidgetTouch = _touchDevice != null && e.TouchDevice.Id == _touchDevice.Id;

            // During pinch: >= 2 fingers left -> keep going; 1 finger -> fall back to single-finger pan; 0 -> finish
            if (_touchCanvasManipActive)
            {
                if (remainPoints.Count >= 2)
                {
                    StartTwoFingerZoom(GetActiveTouchPoints(LayoutGrid));
                }
                else if (remainPoints.Count == 1)
                {
                    _touchCanvasManipActive = false;
                    _touchPanActive = true;
                    _touchPanStart = remainPoints[0];
                    UpdateMatrix();
                    _touchPanStartMatrix = _canvasTransform?.Matrix ?? Matrix.Identity;
                }
                else
                {
                    _touchCanvasManipActive = false;
                }
                // Not dead code. Reachable when finger A short-presses a widget (the long-press timer has not fired,
                // so the drag guard does not block) and finger B then presses empty space to start pan/zoom;
                // _touchDevice is still A, so A lifting ends up here.
                // Teardown is required: the short-press branch toggles widget selection; skipping it silently drops A tap
                // and leaves _touchDevice/_touchWidget behind for the next touch.
                if (isWidgetTouch) FinishWidgetOperation();
                return;
            }

            // Up during single-finger pan
            if (_touchPanActive)
            {
                if (remainPoints.Count == 0)
                {
                    _touchPanActive = false;
                }
                else
                {
                    // A finger is still down: use the remaining finger position as the new origin,
                    // otherwise the next Move subtracts the old origin from the new finger position and the view jumps
                    _touchPanStart = remainPoints[0];
                    _touchPanStartMatrix = _canvasTransform?.Matrix ?? Matrix.Identity;
                }
                // As above: when A short-presses a widget and B starts a pan on empty space, A lifting tears down here
                if (isWidgetTouch) FinishWidgetOperation();
                return;
            }

            // Likewise only the widget own finger performs teardown:
            // otherwise another finger lifting mid-drag would restore the widget early and break the drag
            if (isWidgetTouch) FinishWidgetOperation();
        }

        // Widget touch teardown: on drag, restore scale, snap and raise undo; on short press, toggle selection; then clear state
        private void FinishWidgetOperation()
        {
            if (_widgetDragActive && _touchWidget != null)
            {
                AnimateScaleTo(_touchWidget, 1.0);
                _touchWidget.Control.AlignPositionByGrid();

                Messenger.Default.Send(new WidgetMoveStateMessage { Widget = _touchWidget.Control, IsStarted = false });
                Messenger.Default.Send(new WidgetEditMessage { Widget = _touchWidget.Control, Action = WidgetEditAction.Move, IsStarted = false });

                if (_touchDevice != null) MainScrollViewer.ReleaseTouchCapture(_touchDevice);
            }
            else if (_touchWidget != null && !_touchWidget.Control.Locked)
            {
                // Short tap on a widget toggles selection (equivalent to Ctrl+Click; mouse behaviour unaffected)
                _touchWidget.Control.Selected = !_touchWidget.Control.Selected;
            }

            StopLongPressTimer();
            ClearTouchState();
        }

        // Pinch zoom: record the initial finger distance/position and the starting matrix (only when UseInfiniteCanvas is True)
        private void StartTwoFingerZoom(TouchPointCollection points)
        {
            if (!SimpleIoc.Default.GetInstance<MainViewModel>().WindowSettings.UseInfiniteCanvas) return;

            if (points.Count < 2)
            {
                _touchCanvasManipActive = false;
                return;
            }

            var p1 = points[0].Position;
            var p2 = points[1].Position;
            var distance = (p2 - p1).Length;

            // Finger distance too small (accidental touch): do not enter pinch mode
            if (distance < TwoFingerThreshold)
            {
                _touchCanvasManipActive = false;
                return;
            }

            _touchCanvasManipActive = true;
            _touchCanvasStart1 = p1;
            _touchCanvasStart2 = p2;
            _touchCanvasStartDistance = distance;
            UpdateMatrix();
            _touchCanvasStartMatrix = _canvasTransform?.Matrix ?? Matrix.Identity;
        }

        // Pinch zoom: derive ScaleAt plus follow translation from the current finger distance/position and update the CanvasMatrix
        private void UpdateTwoFingerZoom(TouchPointCollection points)
        {
            if (!_touchCanvasManipActive || points.Count < 2) return;

            var p1 = points[0].Position;
            var p2 = points[1].Position;
            var distance = (p2 - p1).Length;
            if (distance <= 0) return;

            var scale = distance / _touchCanvasStartDistance;
            var newScale = _touchCanvasStartMatrix.M11 * scale;
            // Skip this update when crossing the zoom bounds to avoid extreme matrix values
            if (newScale < CanvasZoomMin || newScale > CanvasZoomMax) return;

            var currentMid = new Point((p1.X + p2.X) / 2, (p1.Y + p2.Y) / 2);
            var startMid = new Point(
                (_touchCanvasStart1.X + _touchCanvasStart2.X) / 2,
                (_touchCanvasStart1.Y + _touchCanvasStart2.Y) / 2);

            var m = _touchCanvasStartMatrix;
            // ScaleAt around the initial midpoint first, then translate by the midpoint delta = simultaneous pinch and pan
            m.ScaleAt(scale, scale, startMid.X, startMid.Y);
            m.Translate(currentMid.X - startMid.X, currentMid.Y - startMid.Y);

            if (_canvasTransform != null)
            {
                _canvasTransform.Matrix = m;
                CanvasContent.SetCurrentValue(Grid.RenderTransformProperty, _canvasTransform);
                ConnectionsOverlay?.RequestRender();
            }
        }

        private void ClearTouchState()
        {
            _widgetDragActive = false;
            _touchWidget = null;
            _touchDevice = null;
        }

        private void StartLongPressTimer()
        {
            StopLongPressTimer();
            _longPressTimer = new DispatcherTimer { Interval = System.TimeSpan.FromMilliseconds(LongPressDurationMs) };
            _longPressTimer.Tick += LongPressTimer_Tick;
            _longPressTimer.Start();
        }

        private void StopLongPressTimer()
        {
            _longPressTimer?.Stop();
            _longPressTimer = null;
        }

        private void LongPressTimer_Tick(object sender, System.EventArgs e)
        {
            StopLongPressTimer();
            if (_touchWidget == null || _touchWidget.Control.Locked || _touchDevice == null) return;

            _widgetDragActive = true;
            _lastDragPoint = _touchStartPoint;
            AnimateScaleTo(_touchWidget, DragScaleFactor);
            MainScrollViewer.CaptureTouch(_touchDevice);

            Messenger.Default.Send(new WidgetMoveStateMessage { Widget = _touchWidget.Control, IsStarted = true });
            Messenger.Default.Send(new WidgetEditMessage { Widget = _touchWidget.Control, Action = WidgetEditAction.Move, IsStarted = true });
        }

        private void AnimateScaleTo(vMixControlContainerDummy widget, double targetScale)
        {
            if (!(widget.RenderTransform is ScaleTransform st))
            {
                st = new ScaleTransform(1, 1);
                widget.RenderTransform = st;
                widget.RenderTransformOrigin = new Point(0.5, 0.5);
            }

            var storyboard = new Storyboard();
            foreach (var prop in new[] { "ScaleX", "ScaleY" })
            {
                var anim = new DoubleAnimation(targetScale, System.TimeSpan.FromMilliseconds(DragAnimationDurationMs))
                {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                };
                Storyboard.SetTarget(anim, widget);
                Storyboard.SetTargetProperty(anim, new PropertyPath($"(RenderTransform).({prop})"));
                storyboard.Children.Add(anim);
            }
            storyboard.Begin();
        }

        // Determine whether the touch lands on a control (button/slider) that handles touch itself
        // (TryFindWidgetForTouch returns false for these; without this check, tapping a button would start canvas panning)
        private bool IsInteractiveElementForTouch(object source)
        {
            var dep = source as DependencyObject;
            while (dep != null && dep != MainScrollViewer)
            {
                if (dep is ButtonBase || dep is Thumb || dep is System.Windows.Controls.ComboBox
                    || dep is System.Windows.Controls.TextBox || dep is System.Windows.Controls.Slider)
                    return true;
                // Text elements such as Run are DependencyObjects but not Visuals, so VisualTreeHelper.GetParent throws
                // InvalidOperationException; fall back to the logical tree for non-Visuals (Run logical parent is its host TextBlock,
                // which is a Visual, so the next iteration returns to the visual tree)
                if (dep is System.Windows.Media.Visual visualDep)
                    dep = System.Windows.Media.VisualTreeHelper.GetParent(visualDep);
                else
                    dep = System.Windows.LogicalTreeHelper.GetParent(dep);
            }
            return false;
        }

        // Collect the positions of all currently active touch points (only the first 2 are used)
        // TouchEventArgs only exposes a singular GetTouchPoint; multiple points come from our own _activeTouchDevices list
        // Returns a TouchPointCollection to match the StartTwoFingerZoom signature
        private TouchPointCollection GetActiveTouchPoints(IInputElement relativeTo)
        {
            var result = new TouchPointCollection();
            var dead = new System.Collections.Generic.List<TouchDevice>();
            foreach (var td in _activeTouchDevices)
            {
                if (result.Count >= 2) break;
                TouchPoint pt = null;
                try
                {
                    pt = td.GetTouchPoint(relativeTo);
                }
                catch (System.Exception)
                {
                    // Touch point is stale (TouchUp lost / device recycled): collect and remove afterwards,
                    // otherwise stale points inflate the finger count and corrupt pinch detection
                    dead.Add(td);
                    continue;
                }
                if (pt != null) result.Add(pt);
            }
            foreach (var td in dead) _activeTouchDevices.Remove(td);
            return result;
        }

        private bool TryFindWidgetForTouch(object source, out vMixControlContainerDummy widget)
        {
            widget = null;
            var dep = source as DependencyObject;
            while (dep != null && dep != MainScrollViewer)
            {
                if (dep is ButtonBase || dep is Thumb || dep is System.Windows.Controls.ComboBox || dep is System.Windows.Controls.TextBox || dep is System.Windows.Controls.Slider)
                    return false;
                if (dep is vMixControlContainerDummy d)
                {
                    widget = d;
                    return true;
                }
                // Same as IsInteractiveElementForTouch: climb via the logical tree for non-Visual text elements to avoid a crash
                if (dep is System.Windows.Media.Visual visualDep)
                    dep = System.Windows.Media.VisualTreeHelper.GetParent(visualDep);
                else
                    dep = System.Windows.LogicalTreeHelper.GetParent(dep);
            }
            return false;
        }

        public Point ToCanvasContentPoint(Point layoutGridPoint, bool infiniteCanvas = true)
        {
            if (!infiniteCanvas) return layoutGridPoint;

            var m = _canvasTransform?.Matrix ?? Matrix.Identity;
            if (m.HasInverse)
            {
                m.Invert();
                return m.Transform(layoutGridPoint);
            }
            return layoutGridPoint;
        }

        private void Layout_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            /*if (SimpleIoc.Default.GetInstance<MainViewModel>().WindowSettings.Locked)
            {
                (sender as ListView).ContextMenu.IsOpen = false;
                e.Handled = true;
            }*/
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            Keyboard.Focus(Layout);
            _ = PrewarmPopupInfrastructureAsync();
        }

        private async Task PrewarmPopupInfrastructureAsync()
        {
            try
            {
                // Run after initial layout to avoid competing with first paint.
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);

                var host = new Grid
                {
                    Width = 1,
                    Height = 1,
                    Visibility = Visibility.Collapsed,
                    IsHitTestVisible = false
                };

                LayoutRoot.Children.Add(host);
                try
                {
                    var combo = new vMixController.Controls.ComboBox
                    {
                        Width = 1,
                        Height = 1,
                        ItemsSource = new[] { "warmup" },
                        SelectedIndex = 0
                    };
                    host.Children.Add(combo);
                    combo.ApplyTemplate();
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    combo.IsDropDownOpen = true;
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    combo.IsDropDownOpen = false;

                    var contextMenu = new ContextMenu
                    {
                        PlacementTarget = host
                    };
                    contextMenu.Items.Add(new MenuItem { Header = "warmup" });
                    contextMenu.IsOpen = true;
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    contextMenu.IsOpen = false;
                }
                finally
                {
                    LayoutRoot.Children.Remove(host);
                }
            }
            catch
            {
                // Best-effort warmup only.
            }
        }

        private void LanguageMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource is MenuItem menuItem && menuItem.Tag is CultureInfo cultureName)
                LocalizationManager.Instance.SetCulture(cultureName.ToString());
        }
    }
}
