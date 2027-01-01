using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace QuickLook
{
    /// <summary>
    /// Slim semi-transparent scrollbars drawn over a ScrollViewer. They flash while the content
    /// scrolls (wheel, drag, keyboard / page buttons) and fade out shortly after scrolling stops.
    /// They are purely indicative (hit-test invisible) so drag-to-pan keeps working everywhere.
    /// </summary>
    public sealed class AutoHideScrollBars : Grid
    {
        readonly ScrollViewer sv;
        readonly Canvas canvas;
        readonly Border vTrack, vThumb, hTrack, hThumb;
        readonly DispatcherTimer hideTimer;
        bool animating;

        public AutoHideScrollBars(ScrollViewer scroll)
        {
            sv = scroll;
            IsHitTestVisible = false;
            ClipToBounds = true;
            Background = Brushes.Transparent;
            Opacity = 0;

            canvas = new Canvas();
            canvas.IsHitTestVisible = false;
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
            canvas.Children.Add(vTrack);
            canvas.Children.Add(vThumb);
            canvas.Children.Add(hTrack);
            canvas.Children.Add(hThumb);
            vTrack.Visibility = vThumb.Visibility = hTrack.Visibility = hThumb.Visibility = Visibility.Collapsed;

            hideTimer = new DispatcherTimer(DispatcherPriority.Background);
            hideTimer.Interval = TimeSpan.FromMilliseconds(650);
            hideTimer.Tick += delegate
            {
                hideTimer.Stop();
                FadeOut();
            };

            sv.ScrollChanged += delegate(object s, ScrollChangedEventArgs e)
            {
                UpdateBars();
                if (Math.Abs(e.VerticalChange) > 0.01 || Math.Abs(e.HorizontalChange) > 0.01)
                {
                    Flash();
                }
            };
            sv.SizeChanged += delegate { UpdateBars(); };
            SizeChanged += delegate { UpdateBars(); };
            Loaded += delegate { UpdateBars(); };
        }

        /// <summary>Show the bars and restart the idle timer (call when the user scrolls).</summary>
        public void Flash()
        {
            UpdateBars();
            if (!HasAnyBar()) return;
            hideTimer.Stop();
            BeginAnimation(OpacityProperty, null);
            Opacity = 1;
            hideTimer.Start();
        }

        void FadeOut()
        {
            if (Opacity <= 0.01) return;
            DoubleAnimation a = new DoubleAnimation(Opacity, 0.0, TimeSpan.FromMilliseconds(220));
            animating = true;
            a.Completed += delegate
            {
                animating = false;
                BeginAnimation(OpacityProperty, null);
                Opacity = 0;
            };
            BeginAnimation(OpacityProperty, a);
        }

        bool HasAnyBar()
        {
            if (sv.Visibility != Visibility.Visible) return false;
            return sv.ExtentHeight > sv.ViewportHeight + 1 || sv.ExtentWidth > sv.ViewportWidth + 1;
        }

        void UpdateBars()
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 1 || h <= 1) { HideBars(); return; }
            bool shown = sv.Visibility == Visibility.Visible;
            double vw = sv.ViewportWidth, vh = sv.ViewportHeight;
            double ew = sv.ExtentWidth, eh = sv.ExtentHeight;
            bool needV = shown && vh > 0 && eh > vh + 1;
            bool needH = shown && vw > 0 && ew > vw + 1;
            vTrack.Visibility = vThumb.Visibility = needV ? Visibility.Visible : Visibility.Collapsed;
            hTrack.Visibility = hThumb.Visibility = needH ? Visibility.Visible : Visibility.Collapsed;
            if (!needV && !needH) return;

            const double bar = 8.0, thick = 5.0, inset = 3.0, crossGap = 4.0;
            if (needV)
            {
                double trackX = w - bar - inset;
                double trackY = inset;
                double trackH = Math.Max(0, h - inset * 2 - (needH ? bar + crossGap : 0));
                if (trackH < 1) { vTrack.Visibility = vThumb.Visibility = Visibility.Collapsed; }
                else
                {
                    double thumbH = Math.Max(26, trackH * Math.Min(1.0, vh / eh));
                    if (thumbH > trackH) thumbH = trackH;
                    double maxOffset = eh - vh;
                    double ratio = maxOffset > 0 ? sv.VerticalOffset / maxOffset : 0;
                    if (ratio < 0) ratio = 0;
                    if (ratio > 1) ratio = 1;
                    Canvas.SetLeft(vTrack, trackX);
                    Canvas.SetTop(vTrack, trackY);
                    vTrack.Height = trackH;
                    Canvas.SetLeft(vThumb, trackX + (bar - thick) / 2.0);
                    Canvas.SetTop(vThumb, trackY + (trackH - thumbH) * ratio);
                    vThumb.Height = thumbH;
                }
            }
            if (needH)
            {
                double trackX = inset;
                double trackY = h - bar - inset;
                double trackW = Math.Max(0, w - inset * 2 - (needV ? bar + crossGap : 0));
                if (trackW < 1) { hTrack.Visibility = hThumb.Visibility = Visibility.Collapsed; }
                else
                {
                    double thumbW = Math.Max(26, trackW * Math.Min(1.0, vw / ew));
                    if (thumbW > trackW) thumbW = trackW;
                    double maxOffset = ew - vw;
                    double ratio = maxOffset > 0 ? sv.HorizontalOffset / maxOffset : 0;
                    if (ratio < 0) ratio = 0;
                    if (ratio > 1) ratio = 1;
                    Canvas.SetLeft(hTrack, trackX);
                    Canvas.SetTop(hTrack, trackY);
                    hTrack.Width = trackW;
                    Canvas.SetLeft(hThumb, trackX + (trackW - thumbW) * ratio);
                    Canvas.SetTop(hThumb, trackY + (bar - thick) / 2.0);
                    hThumb.Width = thumbW;
                }
            }
        }

        void HideBars()
        {
            vTrack.Visibility = vThumb.Visibility = hTrack.Visibility = hThumb.Visibility = Visibility.Collapsed;
        }
    }
}