using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace QuickLook
{
    /// <summary>
    /// Slim semi-transparent scrollbars drawn over a ScrollViewer (auto mode) or driven manually
    /// (image zoom/pan). They flash while the content scrolls and fade out shortly after.
    /// Purely indicative: hit-test invisible, so drag-to-pan keeps working everywhere.
    /// </summary>
    public sealed class AutoHideScrollBars : Grid
    {
        ScrollViewer sv;
        readonly Canvas canvas;
        readonly Border vTrack, vThumb, hTrack, hThumb;
        readonly DispatcherTimer hideTimer;

        public AutoHideScrollBars()
        {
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

        /// <summary>Manual mode: show the bars for a pan/zoom gesture.</summary>
        public void FlashManual(bool needV, double vOffsetRatio, double vViewportRatio,
                                bool needH, double hOffsetRatio, double hViewportRatio)
        {
            Apply(needV, vOffsetRatio, vViewportRatio, needH, hOffsetRatio, hViewportRatio);
            ShowBars();
        }

        public void HideNow()
        {
            hideTimer.Stop();
            BeginAnimation(OpacityProperty, null);
            Opacity = 0;
            HideBars();
        }

        void ShowBars()
        {
            if (!HasAnyBar()) return;
            hideTimer.Stop();
            BeginAnimation(OpacityProperty, null);
            Opacity = 1;
            hideTimer.Start();
        }

        bool HasAnyBar()
        {
            return vTrack.Visibility == Visibility.Visible || hTrack.Visibility == Visibility.Visible;
        }

        void FadeOut()
        {
            if (Opacity <= 0.01) return;
            DoubleAnimation a = new DoubleAnimation(Opacity, 0.0, TimeSpan.FromMilliseconds(220));
            a.Completed += delegate
            {
                BeginAnimation(OpacityProperty, null);
                Opacity = 0;
            };
            BeginAnimation(OpacityProperty, a);
        }

        void Apply(bool needV, double vRatio, double vView, bool needH, double hRatio, double hView)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 1 || h <= 1) { HideBars(); return; }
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
                    double thumbH = Math.Max(26, trackH * Clamp01(vView));
                    if (thumbH > trackH) thumbH = trackH;
                    Canvas.SetLeft(vTrack, trackX);
                    Canvas.SetTop(vTrack, trackY);
                    vTrack.Height = trackH;
                    Canvas.SetLeft(vThumb, trackX + (bar - thick) / 2.0);
                    Canvas.SetTop(vThumb, trackY + (trackH - thumbH) * Clamp01(vRatio));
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
                    double thumbW = Math.Max(26, trackW * Clamp01(hView));
                    if (thumbW > trackW) thumbW = trackW;
                    Canvas.SetLeft(hTrack, trackX);
                    Canvas.SetTop(hTrack, trackY);
                    hTrack.Width = trackW;
                    Canvas.SetLeft(hThumb, trackX + (trackW - thumbW) * Clamp01(hRatio));
                    Canvas.SetTop(hThumb, trackY + (bar - thick) / 2.0);
                    hThumb.Width = thumbW;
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
            vTrack.Visibility = vThumb.Visibility = hTrack.Visibility = hThumb.Visibility = Visibility.Collapsed;
        }
    }
}