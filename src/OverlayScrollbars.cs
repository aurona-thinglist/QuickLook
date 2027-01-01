using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace QuickLook
{
    /// <summary>
    /// Slim semi-transparent scrollbars drawn over a ScrollViewer (auto mode) or driven manually
    /// (image zoom/pan). The thumbs are draggable. They flash while scrolling and fade out shortly
    /// after; the empty area is not hit-testable so drag-to-pan still works everywhere else.
    /// </summary>
    public sealed class AutoHideScrollBars : Grid
    {
        ScrollViewer sv;
        readonly Canvas canvas;
        readonly Border vTrack, vThumb, hTrack, hThumb, vHit, hHit;
        readonly DispatcherTimer hideTimer;

        // Geometry of the bars as last laid out (used for thumb dragging).
        bool hasV, hasH;
        double vTrackTop, vTrackH, vThumbH;
        double hTrackLeft, hTrackW, hThumbW;
        double vRatioCur, hRatioCur;
        bool draggingThumb;
        bool draggingVertical;
        double dragStartMouse, dragStartRatio;
        double dragSpan;

        public AutoHideScrollBars()
        {
            Background = null;
            ClipToBounds = true;
            Opacity = 0;
            // Keep the normal arrow even when the parent pan handler sets a hand cursor.
            Cursor = Cursors.Arrow;

            canvas = new Canvas();
            canvas.Background = null;
            Children.Add(canvas);

            SolidColorBrush trackBrush = new SolidColorBrush(Color.FromArgb(0x24, 0x5A, 0x5A, 0x64));
            SolidColorBrush thumbBrush = new SolidColorBrush(Color.FromArgb(0x9E, 0x70, 0x70, 0x7A));

            vTrack = new Border();
            vTrack.Width = 8;
            vTrack.CornerRadius = new CornerRadius(4);
            vTrack.Background = trackBrush;
            vThumb = new Border();
            vThumb.Width = 5;
            vThumb.CornerRadius = new CornerRadius(2.5);
            vThumb.Background = thumbBrush;
            hTrack = new Border();
            hTrack.Height = 8;
            hTrack.CornerRadius = new CornerRadius(4);
            hTrack.Background = trackBrush;
            hThumb = new Border();
            hThumb.Height = 5;
            hThumb.CornerRadius = new CornerRadius(2.5);
            hThumb.Background = thumbBrush;
            // Larger invisible hit areas around the thin thumbs (easier to grab with the mouse).
            vHit = new Border();
            vHit.Background = Brushes.Transparent;
            vHit.Width = 12;
            hHit = new Border();
            hHit.Background = Brushes.Transparent;
            hHit.Height = 12;
            canvas.Children.Add(vTrack);
            canvas.Children.Add(vThumb);
            canvas.Children.Add(hTrack);
            canvas.Children.Add(hThumb);
            canvas.Children.Add(vHit);
            canvas.Children.Add(hHit);
            vTrack.Visibility = vThumb.Visibility = hTrack.Visibility = hThumb.Visibility = vHit.Visibility = hHit.Visibility = Visibility.Collapsed;

            vHit.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                BeginThumbDrag(true, e, (UIElement)s);
            };
            hHit.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                BeginThumbDrag(false, e, (UIElement)s);
            };

            hideTimer = new DispatcherTimer(DispatcherPriority.Background);
            hideTimer.Interval = TimeSpan.FromMilliseconds(650);
            hideTimer.Tick += delegate
            {
                hideTimer.Stop();
                FadeOut();
            };

            SizeChanged += delegate { UpdateBars(); };
            Loaded += delegate { UpdateBars(); };
        }

        public AutoHideScrollBars(ScrollViewer scroll) : this()
        {
            sv = scroll;
            sv.ScrollChanged += delegate(object s, ScrollChangedEventArgs e)
            {
                UpdateBars();
                if (Math.Abs(e.VerticalChange) > 0.01 || Math.Abs(e.HorizontalChange) > 0.01)
                {
                    ShowBars();
                }
            };
            sv.SizeChanged += delegate { UpdateBars(); };
        }

        /// <summary>Raised while a thumb is dragged in manual mode: vertical? and 0..1 scroll ratio.</summary>
        public event Action<bool, double> ThumbDragged;

        /// <summary>Auto mode: recompute thumb geometry from the attached ScrollViewer.</summary>
        public void UpdateBars()
        {
            if (sv == null) return;
            bool shown = sv.Visibility == Visibility.Visible;
            double vw = sv.ViewportWidth, vh = sv.ViewportHeight;
            double ew = sv.ExtentWidth, eh = sv.ExtentHeight;
            bool needV = shown && vh > 0 && eh > vh + 1;
            bool needH = shown && vw > 0 && ew > vw + 1;
            double vr = (eh - vh) > 0 ? sv.VerticalOffset / (eh - vh) : 0;
            double hr = (ew - vw) > 0 ? sv.HorizontalOffset / (ew - vw) : 0;
            Apply(needV, vr, vh / Math.Max(1, eh), needH, hr, vw / Math.Max(1, ew));
        }

        /// <summary>Manual mode: show the bars for a pan/zoom gesture (ratios are scroll-position based).</summary>
        public void FlashManual(bool needV, double vOffsetRatio, double vViewportRatio,
                                bool needH, double hOffsetRatio, double hViewportRatio)
        {
            Apply(needV, vOffsetRatio, vViewportRatio, needH, hOffsetRatio, hViewportRatio);
            ShowBars();
        }

        public void HideNow()
        {
            draggingThumb = false;
            hideTimer.Stop();
            BeginAnimation(OpacityProperty, null);
            Opacity = 0;
            HideBars();
        }

        void BeginThumbDrag(bool vertical, MouseButtonEventArgs e, UIElement source)
        {
            draggingThumb = true;
            draggingVertical = vertical;
            dragStartMouse = e.GetPosition(this).Y;
            if (!vertical) dragStartMouse = e.GetPosition(this).X;
            dragStartRatio = vertical ? vRatioCur : hRatioCur;
            dragSpan = vertical ? (vTrackH - vThumbH) : (hTrackW - hThumbW);
            if (dragSpan < 1) dragSpan = 1;
            hideTimer.Stop();
            BeginAnimation(OpacityProperty, null);
            Opacity = 1;
            source.CaptureMouse();
            e.Handled = true;
            MouseMove += OnThumbDragMove;
            MouseLeftButtonUp += OnThumbDragUp;
        }

        void OnThumbDragMove(object sender, MouseEventArgs e)
        {
            if (!draggingThumb) return;
            if (e.LeftButton != MouseButtonState.Pressed) { EndThumbDrag(); return; }
            double pos = draggingVertical ? e.GetPosition(this).Y : e.GetPosition(this).X;
            double ratio = dragStartRatio + (pos - dragStartMouse) / dragSpan;
            if (ratio < 0) ratio = 0;
            if (ratio > 1) ratio = 1;
            if (draggingVertical)
            {
                vRatioCur = ratio;
                if (sv != null)
                {
                    double range = sv.ExtentHeight - sv.ViewportHeight;
                    if (range > 0) sv.ScrollToVerticalOffset(range * ratio);
                    UpdateBars();
                }
                else if (ThumbDragged != null)
                {
                    ThumbDragged(true, ratio);
                }
            }
            else
            {
                hRatioCur = ratio;
                if (sv != null)
                {
                    double range = sv.ExtentWidth - sv.ViewportWidth;
                    if (range > 0) sv.ScrollToHorizontalOffset(range * ratio);
                    UpdateBars();
                }
                else if (ThumbDragged != null)
                {
                    ThumbDragged(false, ratio);
                }
            }
            e.Handled = true;
        }

        void OnThumbDragUp(object sender, MouseButtonEventArgs e)
        {
            EndThumbDrag();
            e.Handled = true;
        }

        void EndThumbDrag()
        {
            if (!draggingThumb) return;
            draggingThumb = false;
            MouseMove -= OnThumbDragMove;
            MouseLeftButtonUp -= OnThumbDragUp;
            IInputElement cap = Mouse.Captured;
            if (cap != null) cap.ReleaseMouseCapture();
            if (hasV || hasH) hideTimer.Start();
        }

        void ShowBars()
        {
            if (!HasAnyBar()) return;
            hideTimer.Stop();
            BeginAnimation(OpacityProperty, null);
            Opacity = 1;
            if (!draggingThumb) hideTimer.Start();
        }

        bool HasAnyBar()
        {
            return vTrack.Visibility == Visibility.Visible || hTrack.Visibility == Visibility.Visible;
        }

        void FadeOut()
        {
            if (draggingThumb) return;
            if (Opacity <= 0.01) { HideBars(); return; }
            DoubleAnimation a = new DoubleAnimation(Opacity, 0.0, TimeSpan.FromMilliseconds(220));
            a.Completed += delegate
            {
                if (Opacity < 0.02)
                {
                    BeginAnimation(OpacityProperty, null);
                    Opacity = 0;
                    HideBars();
                }
            };
            BeginAnimation(OpacityProperty, a);
        }

        void Apply(bool needV, double vRatio, double vView, bool needH, double hRatio, double hView)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 1 || h <= 1) { HideBars(); return; }
            vTrack.Visibility = vThumb.Visibility = vHit.Visibility = needV ? Visibility.Visible : Visibility.Collapsed;
            hTrack.Visibility = hThumb.Visibility = hHit.Visibility = needH ? Visibility.Visible : Visibility.Collapsed;
            hasV = needV;
            hasH = needH;
            if (!needV && !needH) return;

            const double bar = 8.0, thick = 5.0, inset = 8.0, crossGap = 4.0;
            if (needV)
            {
                double trackX = w - bar - inset;
                double trackY = inset;
                double trackH = Math.Max(0, h - inset * 2 - (needH ? bar + crossGap : 0));
                if (trackH < 1) { vTrack.Visibility = vThumb.Visibility = vHit.Visibility = Visibility.Collapsed; hasV = false; }
                else
                {
                    double thumbH = Math.Max(26, trackH * Clamp01(vView));
                    if (thumbH > trackH) thumbH = trackH;
                    double ratio = Clamp01(vRatio);
                    vRatioCur = ratio;
                    vTrackTop = trackY;
                    vTrackH = trackH;
                    vThumbH = thumbH;
                    Canvas.SetLeft(vTrack, trackX);
                    Canvas.SetTop(vTrack, trackY);
                    vTrack.Height = trackH;
                    Canvas.SetLeft(vThumb, trackX + (bar - thick) / 2.0);
                    Canvas.SetTop(vThumb, trackY + (trackH - thumbH) * ratio);
                    vThumb.Height = thumbH;
                    Canvas.SetLeft(vHit, trackX + (bar - 12.0) / 2.0);
                    Canvas.SetTop(vHit, trackY + (trackH - thumbH) * ratio);
                    vHit.Height = thumbH;
                }
            }
            if (needH)
            {
                double trackX = inset;
                double trackY = h - bar - inset;
                double trackW = Math.Max(0, w - inset * 2 - (needV ? bar + crossGap : 0));
                if (trackW < 1) { hTrack.Visibility = hThumb.Visibility = hHit.Visibility = Visibility.Collapsed; hasH = false; }
                else
                {
                    double thumbW = Math.Max(26, trackW * Clamp01(hView));
                    if (thumbW > trackW) thumbW = trackW;
                    double ratio = Clamp01(hRatio);
                    hRatioCur = ratio;
                    hTrackLeft = trackX;
                    hTrackW = trackW;
                    hThumbW = thumbW;
                    Canvas.SetLeft(hTrack, trackX);
                    Canvas.SetTop(hTrack, trackY);
                    hTrack.Width = trackW;
                    Canvas.SetLeft(hThumb, trackX + (trackW - thumbW) * ratio);
                    Canvas.SetTop(hThumb, trackY + (bar - thick) / 2.0);
                    hThumb.Width = thumbW;
                    Canvas.SetLeft(hHit, trackX + (trackW - thumbW) * ratio);
                    Canvas.SetTop(hHit, trackY + (bar - 12.0) / 2.0);
                    hHit.Width = thumbW;
                }
            }
        }

        static double Clamp01(double v)
        {
            if (v < 0) return 0;
            if (v > 1) return 1;
            return v;
        }

        void HideBars()
        {
            hasV = hasH = false;
            vTrack.Visibility = vThumb.Visibility = hTrack.Visibility = hThumb.Visibility = vHit.Visibility = hHit.Visibility = Visibility.Collapsed;
        }
    }
}

