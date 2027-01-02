using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace QuickLook
{
    public sealed class PreviewWindow : Window
    {
        const string Xaml = @"<Border xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
        xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        BorderBrush='#33000000' BorderThickness='1' CornerRadius='14'>
  <Border.Resources>
    <Style TargetType='ToolTip'>
      <Setter Property='Foreground' Value='#1C1C1E'/>
      <Setter Property='FontFamily' Value='__FONT__'/>
      <Setter Property='FontSize' Value='12'/>
      <Setter Property='Background' Value='Transparent'/>
      <Setter Property='BorderThickness' Value='0'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='ToolTip'>
            <Border Background='#F5F5F9' BorderBrush='#D0D0D5' BorderThickness='1' CornerRadius='6' Padding='8,5'>
              <ContentPresenter/>
            </Border>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style x:Key='IconButton' TargetType='Button'>
      <Setter Property='Width' Value='32'/>
      <Setter Property='Height' Value='32'/>
      <Setter Property='Margin' Value='2,0'/>
      <Setter Property='Background' Value='Transparent'/>
      <Setter Property='Foreground' Value='#3A3A3C'/>
      <Setter Property='BorderThickness' Value='0'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Focusable' Value='False'/>
      <Setter Property='FontFamily' Value='Segoe MDL2 Assets'/>
      <Setter Property='FontSize' Value='14'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Border x:Name='bd' Background='{TemplateBinding Background}' CornerRadius='8'>
              <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' RecognizesAccessKey='False'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='bd' Property='Background' Value='#DCDCE2'/>
              </Trigger>
              <Trigger Property='IsPressed' Value='True'>
                <Setter TargetName='bd' Property='Background' Value='#C8C8CE'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style x:Key='TextButton' TargetType='Button'>
      <Setter Property='Height' Value='30'/>
      <Setter Property='Margin' Value='4,0'/>
      <Setter Property='Padding' Value='12,0'/>
      <Setter Property='Background' Value='#D9FFFFFF'/>
      <Setter Property='Foreground' Value='#1C1C1E'/>
      <Setter Property='BorderThickness' Value='0'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Focusable' Value='False'/>
      <Setter Property='FontFamily' Value='__FONT__'/>
      <Setter Property='FontSize' Value='12'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Border x:Name='bd' Background='{TemplateBinding Background}' CornerRadius='15' Padding='{TemplateBinding Padding}'>
              <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' RecognizesAccessKey='False'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='bd' Property='Background' Value='#F2FFFFFF'/>
              </Trigger>
              <Trigger Property='IsPressed' Value='True'>
                <Setter TargetName='bd' Property='Background' Value='#C7FFFFFF'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style x:Key='CloseButton' TargetType='Button'>
      <Setter Property='Width' Value='24'/>
      <Setter Property='Height' Value='24'/>
      <Setter Property='Margin' Value='6,0,2,0'/>
      <Setter Property='Background' Value='Transparent'/>
      <Setter Property='Foreground' Value='#3A3A3C'/>
      <Setter Property='BorderThickness' Value='0'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Focusable' Value='False'/>
      <Setter Property='FontFamily' Value='Segoe MDL2 Assets'/>
      <Setter Property='FontSize' Value='9'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Border x:Name='bd' Background='{TemplateBinding Background}' CornerRadius='16' Margin='2'>
              <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' RecognizesAccessKey='False'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='bd' Property='Background' Value='#FF453A'/>
                <Setter Property='Foreground' Value='#FFFFFF'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style x:Key='FullscreenButton' TargetType='Button'>
      <Setter Property='Width' Value='24'/>
      <Setter Property='Height' Value='24'/>
      <Setter Property='Margin' Value='0,0,8,0'/>
      <Setter Property='Background' Value='Transparent'/>
      <Setter Property='Foreground' Value='#3A3A3C'/>
      <Setter Property='BorderThickness' Value='0'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Focusable' Value='False'/>
      <Setter Property='FontFamily' Value='Segoe MDL2 Assets'/>
      <Setter Property='FontSize' Value='10'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Border x:Name='bd' Background='{TemplateBinding Background}' CornerRadius='16' Margin='2'>
              <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' RecognizesAccessKey='False'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='bd' Property='Background' Value='#FFFFFF'/>
                <Setter Property='Foreground' Value='#000000'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
  </Border.Resources>
  <Grid>
    <Image x:Name='GlassBg' Stretch='Fill' IsHitTestVisible='False'/>
    <Border x:Name='GlassVeil' Background='#B0FFFFFF' IsHitTestVisible='False'/>
    <Grid>
      <Grid.RowDefinitions>
        <RowDefinition x:Name='HeaderRow' Height='52'/>
        <RowDefinition Height='*'/>
        <RowDefinition x:Name='FooterRow' Height='58'/>
      </Grid.RowDefinitions>

      <Border x:Name='Header' Grid.Row='0' Panel.ZIndex='10' Background='#33FFFFFF' BorderBrush='#1A000000' BorderThickness='0,0,0,1'>
        <Grid Margin='18,0,12,0'>
          <Grid.ColumnDefinitions>
            <ColumnDefinition Width='Auto'/>
            <ColumnDefinition Width='*'/>
            <ColumnDefinition Width='Auto'/>
          </Grid.ColumnDefinitions>
          <StackPanel Grid.Column='0' Orientation='Horizontal' VerticalAlignment='Center'>
            <Button x:Name='CloseBtn' Style='{StaticResource CloseButton}' Content='&#xE711;' Margin='0,0,4,0' VerticalAlignment='Center'/>
            <Button x:Name='FullscreenBtn' Style='{StaticResource FullscreenButton}' Content='&#xE740;' VerticalAlignment='Center'/>
          </StackPanel>
          <StackPanel Grid.Column='1' VerticalAlignment='Center'>
            <TextBlock x:Name='TitleText' Foreground='#1C1C1E' FontFamily='__FONT__' FontSize='13.5' TextTrimming='CharacterEllipsis' MaxWidth='240' HorizontalAlignment='Left'/>
            <TextBlock x:Name='SubText' Foreground='#73737A' FontFamily='__FONT__' FontSize='11' Margin='0,2,0,0' Visibility='Collapsed'/>
          </StackPanel>
          <StackPanel Grid.Column='2' Orientation='Horizontal' VerticalAlignment='Center'>
            <StackPanel x:Name='NormalButtons' Orientation='Horizontal'>
              <Button x:Name='ZoomResetBtn' Style='{StaticResource TextButton}' Content='还原' Visibility='Collapsed' ToolTip='还原图片缩放'/><Button x:Name='TrimBtn' Style='{StaticResource IconButton}' Content='&#xE7A8;' ToolTip='裁剪视频'/>
              <Button x:Name='RotateBtn' Style='{StaticResource IconButton}' ToolTip='旋转 90°（Shift 逆时针）'>
              <TextBlock Text='&#xE7AD;' FontFamily='Segoe MDL2 Assets' FontSize='15' RenderTransformOrigin='0.5,0.5'>
                <TextBlock.RenderTransform><ScaleTransform ScaleX='-1' ScaleY='1'/></TextBlock.RenderTransform>
              </TextBlock>
            </Button>
              
              <Button x:Name='OpenBtn' Style='{StaticResource TextButton}' Content='打开' ToolTip='用默认应用打开'/>
            </StackPanel>
            <StackPanel x:Name='TrimButtons' Orientation='Horizontal' Visibility='Collapsed'>
              <Button x:Name='TrimResetBtn' Style='{StaticResource TextButton}' Content='复原' ToolTip='退出裁剪'/>
              <Button x:Name='TrimDoneBtn' Style='{StaticResource TextButton}' Content='完成' FontWeight='Bold' ToolTip='完成裁剪'/>
            </StackPanel>
          </StackPanel>
        </Grid>
      </Border>

      <Grid x:Name='Stage' Grid.Row='1' ClipToBounds='True'>
        <TextBlock x:Name='LoadingText' Text='加载中…' Foreground='#8E8E93' FontSize='13' HorizontalAlignment='Center' VerticalAlignment='Center' FontFamily='__FONT__'/>
        <Viewbox x:Name='VideoBox' Stretch='Uniform'>
          <MediaElement x:Name='Player' Stretch='Fill' Width='1920' Height='1080' LoadedBehavior='Manual' UnloadedBehavior='Manual' ScrubbingEnabled='True'/>
        </Viewbox>
        <Viewbox x:Name='ImageBox' Stretch='Uniform' Visibility='Collapsed'>
          <Image x:Name='Pic' Stretch='Uniform'/>
        </Viewbox>
        <ScrollViewer x:Name='OfficeScroll' Visibility='Collapsed' VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Auto'/>

        <StackPanel x:Name='ErrorPanel' Visibility='Collapsed' HorizontalAlignment='Center' VerticalAlignment='Center'>
          <TextBlock Text='无法预览' Foreground='#1C1C1E' FontSize='16' HorizontalAlignment='Center' FontFamily='__FONT__'/>
          <TextBlock x:Name='ErrorDetail' Foreground='#73737A' FontSize='12' Margin='0,10,0,0' MaxWidth='560' TextWrapping='Wrap' TextAlignment='Center' FontFamily='__FONT__'/>
        </StackPanel>
      </Grid>

      <Border x:Name='Footer' Grid.Row='2' Panel.ZIndex='10' Background='#33FFFFFF' BorderBrush='#1A000000' BorderThickness='0,1,0,0'>
        <Grid Margin='14,0'>
          <Grid x:Name='VideoControls'>
            <Grid.ColumnDefinitions>
              <ColumnDefinition Width='Auto'/>
              <ColumnDefinition Width='Auto'/>
              <ColumnDefinition Width='Auto'/>
              <ColumnDefinition Width='*'/>
              <ColumnDefinition Width='Auto'/>
              <ColumnDefinition Width='Auto'/>
            </Grid.ColumnDefinitions>
            <Button x:Name='Back10Btn' Grid.Column='0' Style='{StaticResource IconButton}' Width='42' ToolTip='后退 10 秒'>
              <Grid Width='26' Height='26'>
                <Path Data='M 8,4.3 A 10,10 0 0 0 13,23 M 13,23 A 10,10 0 0 0 18,4.3' Width='26' Height='26' HorizontalAlignment='Left' VerticalAlignment='Top' Stretch='None' Stroke='{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}' StrokeThickness='2' StrokeStartLineCap='Round' StrokeEndLineCap='Round'/>
                <Path Data='M 16.9,2.3 L 16.9,6.3 L 11.2,4.3 Z M 16.6,3.7 L 18.5,3.7 L 18.5,4.9 L 16.6,4.9 Z' Width='26' Height='26' HorizontalAlignment='Left' VerticalAlignment='Top' Stretch='None' Fill='{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}'/>
                <TextBlock x:Name='BackLabel' FontFamily='__FONT__' FontSize='8' FontWeight='Bold' Foreground='{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}' HorizontalAlignment='Center' VerticalAlignment='Center' Margin='0,1,0,0'/>
              </Grid>
            </Button>
            <Button x:Name='PlayBtn' Grid.Column='1' Style='{StaticResource IconButton}' Width='42' ToolTip='播放 / 暂停'>
              <Grid Width='26' Height='26'>
                <Path x:Name='PlayGlyph' Data='M 8.2,4.6 L 20.2,13 L 8.2,21.4 Z' Fill='{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}'/>
              </Grid>
            </Button>
            <Button x:Name='Fwd10Btn' Grid.Column='2' Style='{StaticResource IconButton}' Width='42' ToolTip='前进 10 秒'>
              <Grid Width='26' Height='26'>
                <Path Data='M 8,4.3 A 10,10 0 0 0 13,23 M 13,23 A 10,10 0 0 0 18,4.3' Width='26' Height='26' HorizontalAlignment='Left' VerticalAlignment='Top' Stretch='None' Stroke='{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}' StrokeThickness='2' StrokeStartLineCap='Round' StrokeEndLineCap='Round'/>
                <Path Data='M 8.1,2.2 L 8.1,6.4 L 13.2,4.3 Z' Width='26' Height='26' HorizontalAlignment='Left' VerticalAlignment='Top' Stretch='None' Fill='{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}'/>
                <TextBlock x:Name='FwdLabel' FontFamily='__FONT__' FontSize='8' FontWeight='Bold' Foreground='{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}' HorizontalAlignment='Center' VerticalAlignment='Center' Margin='0,1,0,0'/>
              </Grid>
            </Button>
            <Grid x:Name='ProgressHost' Grid.Column='3' Height='22' Margin='10,0' Background='Transparent' VerticalAlignment='Center'>
              <Border x:Name='TrackBg' Height='4' CornerRadius='2' Background='#C7C7CC' VerticalAlignment='Center'/>
              <Border x:Name='TrackFill' Height='4' CornerRadius='2' Background='#2C2C2E' HorizontalAlignment='Left' VerticalAlignment='Center' Width='0'/>
              <Border x:Name='TrackThumb' Width='3' Height='14' CornerRadius='1.5' Background='#2C2C2E' HorizontalAlignment='Left' VerticalAlignment='Center'/>
            </Grid>
            <TextBlock x:Name='TimeText' Grid.Column='4' Foreground='#636366' FontFamily='__FONT__' FontSize='12' FontWeight='Bold' VerticalAlignment='Center' Margin='0,0,8,0' Text='0:00 / 0:00'/>
            <Button x:Name='MuteBtn' Grid.Column='5' Style='{StaticResource IconButton}' Content='&#xE767;' FontSize='13' ToolTip='音量'/>
            <Popup x:Name='VolumePopup' PlacementTarget='{Binding ElementName=MuteBtn}' Placement='Top' StaysOpen='False' AllowsTransparency='True' PopupAnimation='Fade'>
              <Border Background='#EDEDF2' CornerRadius='8' Padding='6,10' Margin='0,0,0,6'>
                <StackPanel>

                <Slider x:Name='VolumeSlider' Orientation='Vertical' Height='80' Width='20' Minimum='0' Maximum='1' Value='1' IsMoveToPointEnabled='True'>
                  <Slider.Template>
                    <ControlTemplate TargetType='Slider'>
                      <Grid>
                        <Border Width='4' CornerRadius='2' Background='#66000000' HorizontalAlignment='Center' VerticalAlignment='Stretch'/>
                        <Track x:Name='PART_Track' Orientation='Vertical'>
                          <Track.DecreaseRepeatButton>
                            <RepeatButton Command='Slider.DecreaseLarge' Opacity='0' Focusable='False'/>
                          </Track.DecreaseRepeatButton>
                          <Track.IncreaseRepeatButton>
                            <RepeatButton Command='Slider.IncreaseLarge' Opacity='0' Focusable='False'/>
                          </Track.IncreaseRepeatButton>
                          <Track.Thumb>
                            <Thumb Width='12' Height='12'>
                              <Thumb.Template>
                                <ControlTemplate TargetType='Thumb'>
                                  <Ellipse Fill='#3A3A3C' Width='12' Height='12'/>
                                </ControlTemplate>
                              </Thumb.Template>
                            </Thumb>
                          </Track.Thumb>
                        </Track>
                      </Grid>
                    </ControlTemplate>
                  </Slider.Template>
                </Slider>
                </StackPanel>
              </Border>
            </Popup>

          </Grid>
          <TextBlock x:Name='ImageInfo' Foreground='#636366' FontFamily='__FONT__' FontSize='12' VerticalAlignment='Center' Visibility='Collapsed'/>

          <Grid x:Name='TrimPanel' Visibility='Collapsed' Background='#33FFFFFF'>
            <Grid Margin='16,0'>
              <Canvas x:Name='TrimCanvas' Background='Transparent' VerticalAlignment='Center' Height='40'>
                <Image x:Name='TrimThumbs' Width='0' Height='40' Stretch='Fill' Canvas.Top='0'/>
                <Border x:Name='TrimMaskLeft' Background='#70000000' Canvas.Top='0' Height='40'/>
                <Border x:Name='TrimMaskRight' Background='#70000000' Canvas.Top='0' Height='40'/>
                <Border x:Name='TrimTrackBg' Height='6' CornerRadius='3' Background='#D8D8DE' Canvas.Top='17' Opacity='0.35'/>
                <Border x:Name='TrimSelection' Height='40' Background='Transparent' BorderBrush='#FCCB0A' BorderThickness='1.5' CornerRadius='3' Canvas.Top='0'/>
                <Border x:Name='TrimStartHandle' Width='13' Height='40' Background='#FCCB0A' CornerRadius='2,4,4,2' Canvas.Top='0'>
                  <StackPanel Orientation='Horizontal' HorizontalAlignment='Center' VerticalAlignment='Center'>
                    <Border Width='2' Height='12' Background='#1A1A1A' CornerRadius='1' Margin='0,0,0.5,0'/>
                    <Border Width='2' Height='12' Background='#1A1A1A' CornerRadius='1'/>
                  </StackPanel>
                </Border>
                <Border x:Name='TrimEndHandle' Width='13' Height='40' Background='#FCCB0A' CornerRadius='4,2,2,4' Canvas.Top='0'>
                  <StackPanel Orientation='Horizontal' HorizontalAlignment='Center' VerticalAlignment='Center'>
                    <Border Width='2' Height='12' Background='#1A1A1A' CornerRadius='1' Margin='0,0,0.5,0'/>
                    <Border Width='2' Height='12' Background='#1A1A1A' CornerRadius='1'/>
                  </StackPanel>
                </Border>
              </Canvas>
              <Border HorizontalAlignment='Center' VerticalAlignment='Top' Margin='0,-19,0,0' Background='#99000000' CornerRadius='5' Padding='8,2' IsHitTestVisible='False'>
                <TextBlock x:Name='TrimRangeText' Foreground='#FFFFFF' FontFamily='__FONT__' FontSize='11' FontWeight='Bold'/>
              </Border>
            </Grid>
          </Grid>
        </Grid>
      </Border>
    </Grid>

    <Canvas x:Name='BubbleLayer' IsHitTestVisible='False'>
      <Border x:Name='TimeBubble' Visibility='Collapsed'>
        <StackPanel>
          <Border Background='#F5F5F9' BorderBrush='#C8C8CE' BorderThickness='1' CornerRadius='8' Padding='12,5'>
            <TextBlock x:Name='BubbleText' Foreground='#1C1C1E' FontFamily='__FONT__' FontSize='12' FontWeight='Bold' HorizontalAlignment='Center'/>
          </Border>
          <Path Data='M 0,0 L 8,0 L 4,5 Z' Fill='#F5F5F9' Stroke='#C8C8CE' StrokeThickness='1' HorizontalAlignment='Center' Margin='0,-1,0,0'/>
        </StackPanel>
      </Border>
    </Canvas>
  </Grid>
</Border>";

        public static string PreviewXaml
        {
            get { return Xaml; }
        }

        readonly List<VideoItem> items;
        int index;
        double angle;
        bool isPlaying;
        bool muted;
        bool draggingProgress;
        bool closing;
        bool activatedOnce;
        bool suppressDeactivate;
        bool mediaOpened;
        int openRetries;
        bool isImage;
        bool isAudio;
        bool isText;
        int seekStep = 10;
        string defaultAppName = "默认应用";

        MediaElement player;
        Image pic;
        Viewbox videoBox;
        Viewbox imageBox;

        StackPanel errorPanel;
        TextBlock errorDetail;
        TextBlock titleText;
        TextBlock subText;
        TextBlock timeText;
        Border header;
        RowDefinition headerRow;
        Border footer;
        Grid progressHost;
        Border trackFill;
        Border trackThumb;
        Button playBtn;
        System.Windows.Shapes.Path playGlyph;
        Button muteBtn;
        System.Windows.Controls.Primitives.Popup volumePopup;
        Slider volumeSlider;

        Button back10Btn;
        Button fwd10Btn;
        Button trimResetBtn;
        Button trimDoneBtn;
        Grid trimPanel;
        StackPanel normalButtons;
        StackPanel trimButtons;
        Canvas trimCanvas;
        Border trimTrackBg;
        Border trimSelection;
        Border trimStartHandle;
        Border trimEndHandle;
        TextBlock trimRangeText;
        Image trimThumbs;
        Image trimFramePreview;
        Border trimMaskLeft;
        Border trimMaskRight;
        string trimThumbPath;
        BitmapSource trimThumbCache;
        bool trimMode;
        bool trimWasPlaying;
        double trimStart;
        double trimEnd;
        double trimTotal;
        int trimDrag;
        int lastTrimSeekTick;
        double dragRatio = -1;
        int lastProgressSeekTick;
        RowDefinition footerRow;
        FrameworkElement rootElement;
        ScaleTransform contentScale;
        Button trimBtn;
        Button rotateBtn;

        Button openBtn;
        TextBlock openBtnText;
        Button closeBtn;
        Grid videoControls;
        TextBlock imageInfo;
        Grid audioBox;
        TextBlock audioDurationText;
        Border trackBg;
        TextBlock back10Label;
        TextBlock fwd10Label;
        Border audioArt;
        TextBlock audioNote;
        Brush audioArtFallback;
        Grid convertPanel;
        TextBlock convertText;
        ProgressBar convertBar;
        Process convertProcess;
        string convertTempPath;
        string convertFinalPath;
        string convertSourcePath;
        double convertTotal;
        int convertGeneration;
        Grid rotationPanel;
        TextBlock rotationText;
        ProgressBar rotationBar;
        DispatcherTimer rotationPromptTimer;
        bool rotationInProgress;
        int rotationGeneration;
        Process rotationProcess;
        string rotationTempPath;
        double rotationTotal;
        bool rotationGpuAttempt;
        DispatcherTimer imageRotateTimer;
        bool imageRotateSaving;
        bool imageRotationHandedOff;
        bool rotationPromptOpen;
        bool converting;
        bool triedConverted;
        bool convertFailed;
        MpvPlayer mpvPlayer;
        System.Windows.Forms.Integration.WindowsFormsHost mpvHost;
        System.Windows.Forms.Panel mpvPanel;
        bool triedMpv;
        bool usingMpv;
        bool mpvLoaded;
        int mpvStartTick;
        int mediaNaturalW;
        int mediaNaturalH;
        TextBlock loadingText;
        Grid stage;
        TextBox textViewer;
        Image glassBg;
        double imageZoom = 1;
        TransformGroup imageTransform;
        AutoHideScrollBars imageScrollBars;
        ScaleTransform imageZoomTransform;
        TranslateTransform imagePanTransform;
        bool draggingImage;
        bool arrowRight;
        bool arrowHolding;
        int arrowDownTick;
        DispatcherTimer arrowTimer;
        Point imageDragStart;
        Button zoomResetBtn;
        Button fullscreenBtn;
        Grid headerGrid;
        bool isFullscreen;
        DispatcherTimer selectionTimer;
        int resizeEdges;
        bool resizingWindow;
        Point resizeStartScreen;
        Rect resizeStartRect;
        bool resizeAspectLocked;
        double resizeAspect;
        double resizeChromeH;
        List<ShellContext.GridItem> gridItems;
        IntPtr explorerWindow;
        ScrollViewer officeScroll;
        OfficePageViewer officeViewer;
        int officeGeneration;
        Border glassVeil;
        double officeScale = 1;
        bool isOffice;
        Rect savedWindowRect;
        Canvas bubbleLayer;
        Border timeBubble;
        TextBlock bubbleText;
        DispatcherTimer timer;
        DispatcherTimer openWatchdog;
        bool animated;
        double startScale = 0.2;
        double originX;
        double originY;
        double targetW;
        double targetH;
        double iconW;
        double iconH;
        double iconX;
        double iconY;

        bool prewarmMode;

        public PreviewWindow(List<VideoItem> items, int startIndex, bool prewarm = false)
        {
            prewarmMode = prewarm;
            explorerWindow = Native.GetForegroundWindow();
            this.items = items;
            index = Math.Max(0, Math.Min(items.Count - 1, startIndex));

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Background = Theme.IsDark
                ? new SolidColorBrush(Color.FromRgb(0x1B, 0x1B, 0x1E))
                : new SolidColorBrush(Color.FromRgb(0xF5, 0xF5, 0xF7));
            UseLayoutRounding = true;
            Title = "快览";
            FontFamily = Theme.UiFont;

            Rect wa = SystemParameters.WorkArea;
            double dpiScale = GetDpiScale();
            int t0 = Environment.TickCount;

            // Origin: the selected file's icon rectangle (fallback: the explorer window center).
            Rect originRect = new Rect(wa.Left + wa.Width / 2 - 40, wa.Top + wa.Height / 2 - 30, 80, 60);
            try
            {
                IntPtr fg = Native.GetForegroundWindow();
                Rect? icon = ShellContext.GetSelectedItemBounds(fg);
                Log.Write("t-uia " + (Environment.TickCount - t0));
                if (icon.HasValue)
                {
                    Rect r = icon.Value;
                    originRect = new Rect(r.X / dpiScale, r.Y / dpiScale, r.Width / dpiScale, r.Height / dpiScale);
                }
                else if (fg != IntPtr.Zero)
                {
                    Native.RECT wr;
                    if (Native.GetWindowRect(fg, out wr) && wr.Right > wr.Left && wr.Bottom > wr.Top)
                    {
                        originRect = new Rect(wr.Left / dpiScale, wr.Top / dpiScale,
                            (wr.Right - wr.Left) / dpiScale, (wr.Bottom - wr.Top) / dpiScale);
                    }
                }
            }
            catch
            {
            }

            iconW = Math.Min(220, Math.Max(90, originRect.Width));
            iconH = Math.Min(160, Math.Max(70, originRect.Height));
            iconX = originRect.X + (originRect.Width - iconW) / 2;
            iconY = originRect.Y + (originRect.Height - iconH) / 2;
            originX = originRect.X + originRect.Width / 2;
            originY = originRect.Y + originRect.Height / 2;

            bool initialIsImage = AppInfo.IsImage(items[index].Path);
            bool initialIsOffice = AppInfo.IsOffice(items[index].Path);
            bool initialIsAudio = AppInfo.IsAudio(items[index].Path);
            bool initialIsText = AppInfo.IsText(items[index].Path);
            int mediaW, mediaH;
            if (initialIsAudio)
            {
                mediaW = 900;
                mediaH = 470;
            }
            else if (initialIsOffice)
            {
                mediaW = 860;
                mediaH = 420;
            }
            else if (initialIsText)
            {
                mediaW = 820;
                mediaH = 680;
            }
            else if (initialIsImage)
            {
                // Read only the container header (fast, even for RAW) so the window opens at the final size.
                mediaW = 16;
                mediaH = 9;
                try
                {
                    BitmapDecoder header = BitmapDecoder.Create(new Uri(items[index].Path), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                    if (header.Frames.Count > 0)
                    {
                        mediaW = header.Frames[0].PixelWidth;
                        mediaH = header.Frames[0].PixelHeight;
                    }
                }
                catch
                {
                    mediaW = 16;
                    mediaH = 9;
                }
            }
            else
            {
                ShellContext.GetMediaSize(items[index].Path, out mediaW, out mediaH);
            }
            if (mediaW <= 0 || mediaH <= 0)
            {
                mediaW = 16;
                mediaH = 9;
            }
            Log.Write("t-media " + (Environment.TickCount - t0));
            double[] target;
            if (initialIsAudio)
            {
                double aw = Math.Min(wa.Width * 0.64, 800);
                double ah = Math.Min(wa.Height * 0.64, 430);
                if (aw < 360) aw = 360;
                if (ah < 240) ah = 240;
                target = new double[] { aw, ah };
            }
            else if (initialIsOffice && IsDocPagePath(items[index].Path))
            {
                Rect wa2 = SystemParameters.WorkArea;
                double ah = Math.Min(wa2.Height * 0.92, 1200);
                double aw = Math.Min(wa2.Width * 0.86, (ah - 58) * (794.0 / 1122.7));
                target = new double[] { Math.Max(320, aw), Math.Max(240, ah) };
            }
            else
            {
                target = ComputeSize(wa, mediaW, mediaH, AppInfo.IsImage(items[index].Path) || initialIsOffice);
            }
            targetW = target[0];
            targetH = target[1];

            // The window frame is fixed at its final size; the content scales up from the icon inside it.
            Width = targetW;
            Height = targetH;
            Left = wa.Left + (wa.Width - targetW) / 2;
            Top = wa.Top + (wa.Height - targetH) / 2;
            Opacity = 0;

            Content = BuildUi(Theme.ApplyFont(Theme.Apply(Xaml)));
            Log.Write("t-ui " + (Environment.TickCount - t0));
            contentScale = new ScaleTransform(1, 1);
            rootElement.Width = targetW;
            rootElement.Height = targetH;
            rootElement.RenderTransform = contentScale;
            double ox = (originX - Left) / Math.Max(1, targetW);
            double oy = (originY - Top) / Math.Max(1, targetH);
            rootElement.RenderTransformOrigin = new Point(
                Math.Max(0.01, Math.Min(0.99, ox)),
                Math.Max(0.01, Math.Min(0.99, oy)));
            startScale = Math.Max(0.10, Math.Min(1.0, iconW / Math.Max(1, targetW)));
            contentScale.ScaleX = startScale;
            contentScale.ScaleY = startScale;

            BitmapSource glass = Glass.CaptureBlurred(wa);
            Log.Write("t-glass " + (Environment.TickCount - t0));
            if (glass != null) glassBg.Source = glass;

            WireEvents();
            if (initialIsText || initialIsImage || initialIsOffice)
            {
                footerRow.Height = new GridLength(0);
                if (footer != null) footer.Visibility = Visibility.Collapsed;
            }
            if (!initialIsImage && !initialIsOffice && !initialIsAudio && !initialIsText)
            {
                ApplyVideoOrientation(mediaW, mediaH);
            }
            titleText.Text = items[index].Name;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(UpdateTitleTooltip));
            Log.Write("preview ready in " + (Environment.TickCount - t0) + "ms");

            Loaded += delegate
            {
                if (prewarmMode)
                {
                    // Keep the warm-up window at Opacity 0 (no open animation) so it is never
                    // visible even if WPF clamps its off-screen position. Do not load anything:
                    // this window only exists to warm XAML / layout / the first render target.
                    Opacity = 0;
                    StartAudioPrewarm();
                    return;
                }
                Opacity = 0;
                RunContentScaleAnimation(startScale, 1.0, 240, false);

                DispatcherTimer kick = new DispatcherTimer(DispatcherPriority.Background);
                kick.Interval = TimeSpan.FromMilliseconds(120);
                kick.Tick += delegate
                {
                    kick.Stop();
                    LoadItem(index);
                };
                kick.Start();
                timer = new DispatcherTimer(DispatcherPriority.Background);
                timer.Interval = TimeSpan.FromMilliseconds(100);
                timer.Tick += delegate { UpdateProgress(); };
                timer.Start();
            };
        }

        void RunContentScaleAnimation(double from, double to, int durationMs, bool closeAfter)
        {
            int startTick = Environment.TickCount;
            DispatcherTimer anim = new DispatcherTimer(DispatcherPriority.Render);
            anim.Interval = TimeSpan.FromMilliseconds(15);
            anim.Tick += delegate
            {
                double p = Math.Min(1.0, (Environment.TickCount - startTick) / (double)durationMs);
                double e = closeAfter ? p * p : 1.0 - Math.Pow(1.0 - p, 3.0);
                double s = from + (to - from) * e;
                if (contentScale != null)
                {
                    contentScale.ScaleX = s;
                    contentScale.ScaleY = s;
                }
                if (closeAfter) Opacity = 1 - 0.85 * e;
                else Opacity = Math.Min(1.0, 0.15 + e * 1.35);
                if (p >= 1.0)
                {
                    anim.Stop();
                    if (contentScale != null)
                    {
                        contentScale.ScaleX = to;
                        contentScale.ScaleY = to;
                    }
                    if (closeAfter)
                    {
                        try { Close(); } catch { }
                    }
                }
            };
            anim.Start();
        }

        static double[] ComputeSize(Rect wa, double contentW, double contentH, bool imageMode)
        {
            const double headerH = 52;
            double footerH = imageMode ? 0 : 58;
            double availW = wa.Width * 0.86;
            double availH = wa.Height * 0.86 - headerH - footerH;
            double scale = Math.Min(availW / contentW, availH / contentH);
            if (scale > 1.0) scale = 1.0;
            if (scale <= 0) return new double[] { 620, 360 };
            double w = contentW * scale;
            double h = contentH * scale + headerH + footerH;
            w = Math.Max(w, 320);
            h = Math.Max(h, 240);
            return new double[] { Math.Min(w, wa.Width), Math.Min(h, wa.Height) };
        }

        static double[] GetOrigin(Rect wa)
        {
            try
            {
                IntPtr fg = Native.GetForegroundWindow();
                Native.RECT r;
                if (fg != IntPtr.Zero && Native.GetWindowRect(fg, out r) && r.Right > r.Left && r.Bottom > r.Top)
                {
                    double scale = GetDpiScale();
                    double cx = ((r.Left + r.Right) / 2.0) / scale;
                    double cy = ((r.Top + r.Bottom) / 2.0) / scale;
                    if (cx > wa.Left && cx < wa.Right && cy > wa.Top && cy < wa.Bottom)
                    {
                        return new double[] { cx, cy };
                    }
                }
            }
            catch
            {
            }
            return new double[] { wa.Left + wa.Width / 2, wa.Top + wa.Height / 2 };
        }

        static double GetDpiScale()
        {
            try
            {
                uint dpi = Native.GetDpiForSystem();
                if (dpi > 0) return dpi / 96.0;
            }
            catch
            {
            }
            return 1.0;
        }

        UIElement BuildUi(string xaml)
        {
            object root = XamlReader.Parse(xaml);
            FrameworkElement fe = root as FrameworkElement;
            if (fe == null) throw new InvalidOperationException("bad ui");

            player = (MediaElement)fe.FindName("Player");
            pic = (Image)fe.FindName("Pic");
            videoBox = (Viewbox)fe.FindName("VideoBox");
            imageBox = (Viewbox)fe.FindName("ImageBox");
            stage = (Grid)fe.FindName("Stage");
            officeScroll = (ScrollViewer)fe.FindName("OfficeScroll");
            glassVeil = (Border)fe.FindName("GlassVeil");
            if (officeScroll != null)
            {
                officeScroll.SizeChanged += delegate
                {
                    if (officeScroll.Visibility == Visibility.Visible) FitOfficeContent();
                };
            }
            errorPanel = (StackPanel)fe.FindName("ErrorPanel");
            errorDetail = (TextBlock)fe.FindName("ErrorDetail");
            titleText = (TextBlock)fe.FindName("TitleText");
            subText = (TextBlock)fe.FindName("SubText");
            timeText = (TextBlock)fe.FindName("TimeText");
            header = (Border)fe.FindName("Header");
            headerRow = (RowDefinition)fe.FindName("HeaderRow");
            footer = (Border)fe.FindName("Footer");
            progressHost = (Grid)fe.FindName("ProgressHost");
            trackFill = (Border)fe.FindName("TrackFill");
            trackBg = (Border)fe.FindName("TrackBg");
            trackThumb = (Border)fe.FindName("TrackThumb");
            playBtn = (Button)fe.FindName("PlayBtn");
            playGlyph = (System.Windows.Shapes.Path)fe.FindName("PlayGlyph");
            muteBtn = (Button)fe.FindName("MuteBtn");
            volumePopup = (System.Windows.Controls.Primitives.Popup)fe.FindName("VolumePopup");
            volumeSlider = (Slider)fe.FindName("VolumeSlider");

            if (volumeSlider != null)
            {

            }
            if (volumeSlider != null)
            {
                volumeSlider.ValueChanged += delegate
                {
                    try
                    {
                        if (mpvPlayer != null) mpvPlayer.SetVolume(volumeSlider.Value);
                        else if (player != null) player.Volume = volumeSlider.Value;
                    }
                    catch { }

                    UpdateMuteGlyph();
                };
            }
            back10Btn = (Button)fe.FindName("Back10Btn");
            back10Label = (TextBlock)fe.FindName("BackLabel");
            fwd10Label = (TextBlock)fe.FindName("FwdLabel");
            fwd10Btn = (Button)fe.FindName("Fwd10Btn");
            normalButtons = (StackPanel)fe.FindName("NormalButtons");
            trimButtons = (StackPanel)fe.FindName("TrimButtons");
            trimPanel = (Grid)fe.FindName("TrimPanel");
            trimCanvas = (Canvas)fe.FindName("TrimCanvas");
            trimTrackBg = (Border)fe.FindName("TrimTrackBg");
            trimSelection = (Border)fe.FindName("TrimSelection");
            trimStartHandle = (Border)fe.FindName("TrimStartHandle");
            trimEndHandle = (Border)fe.FindName("TrimEndHandle");
            trimRangeText = (TextBlock)fe.FindName("TrimRangeText");
            trimThumbs = (Image)fe.FindName("TrimThumbs");
            trimFramePreview = (Image)fe.FindName("TrimFramePreview");
            trimMaskLeft = (Border)fe.FindName("TrimMaskLeft");
            trimMaskRight = (Border)fe.FindName("TrimMaskRight");
            trimResetBtn = (Button)fe.FindName("TrimResetBtn");
            trimDoneBtn = (Button)fe.FindName("TrimDoneBtn");
            footerRow = (RowDefinition)fe.FindName("FooterRow");
            rootElement = fe;
            trimBtn = (Button)fe.FindName("TrimBtn");
            rotateBtn = (Button)fe.FindName("RotateBtn");

            openBtn = (Button)fe.FindName("OpenBtn");
            openBtnText = new TextBlock();
            openBtnText.TextTrimming = TextTrimming.CharacterEllipsis;
            openBtnText.TextWrapping = TextWrapping.NoWrap;
            openBtnText.MaxWidth = 150;
            openBtnText.VerticalAlignment = VerticalAlignment.Center;
            openBtnText.Text = "打开";
            openBtn.Content = openBtnText;
            openBtn.ToolTip = "用默认应用打开";
            closeBtn = (Button)fe.FindName("CloseBtn");
            videoControls = (Grid)fe.FindName("VideoControls");
            imageInfo = (TextBlock)fe.FindName("ImageInfo");
            zoomResetBtn = (Button)fe.FindName("ZoomResetBtn");
            fullscreenBtn = (Button)fe.FindName("FullscreenBtn");
            if (fullscreenBtn != null) fullscreenBtn.Click += delegate { ToggleFullscreen(); };
            loadingText = (TextBlock)fe.FindName("LoadingText");
            glassBg = (Image)fe.FindName("GlassBg");
            stage = (Grid)fe.FindName("Stage");
            officeScroll = (ScrollViewer)fe.FindName("OfficeScroll");
            glassVeil = (Border)fe.FindName("GlassVeil");
            if (officeScroll != null)
            {
                officeScroll.SizeChanged += delegate
                {
                    if (officeScroll.Visibility == Visibility.Visible) FitOfficeContent();
                };
                if (stage != null)
                {
                    stage.Children.Add(new AutoHideScrollBars(officeScroll));
                }
            }
            bubbleLayer = (Canvas)fe.FindName("BubbleLayer");
            timeBubble = (Border)fe.FindName("TimeBubble");
            bubbleText = (TextBlock)fe.FindName("BubbleText");
            return (UIElement)root;
        }

        void WireEvents()
        {
            header.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState != MouseButtonState.Pressed) return;
                DependencyObject src = e.OriginalSource as DependencyObject;
                while (src != null && src != header)
                {
                    if (src is Button) return;
                    src = VisualTreeHelper.GetParent(src);
                }
                try { DragMove(); } catch { }
            };
            stage.MouseLeftButtonUp += delegate { if (!isImage) TogglePlay(); };

            closeBtn.Click += delegate { RequestClose(); };
            trimBtn.Click += delegate { OnTrimClick(); };
            rotateBtn.Click += delegate { Rotate(90); };
            rotateBtn.MouseRightButtonUp += delegate { e_RightRotate(); };

            openBtn.Click += delegate { AppInfo.OpenWithDefault(items[index].Path); };
            playBtn.Click += delegate { TogglePlay(); };
            muteBtn.Click += delegate { ToggleMute(); };

            if (volumePopup != null)
            {
                muteBtn.MouseEnter += delegate { volumePopup.IsOpen = true; };
                DispatcherTimer hoverPoll = new DispatcherTimer();
                hoverPoll.Interval = TimeSpan.FromMilliseconds(180);
                hoverPoll.Tick += delegate
                {
                    if (!volumePopup.IsOpen) return;
                    Native.POINT cursor;
                    Native.GetCursorPos(out cursor);
                    bool overButton = HitTestElement(muteBtn, cursor.X, cursor.Y);
                    Border pb = volumePopup.Child as Border;
                    bool overPopup = HitTestElement(pb, cursor.X, cursor.Y);
                    if (!overButton && !overPopup) volumePopup.IsOpen = false;
                };
                hoverPoll.Start();
            }
            back10Btn.Click += delegate { SeekBy(-seekStep); };
            fwd10Btn.Click += delegate { SeekBy(seekStep); };
            trimResetBtn.Click += delegate { ExitTrimMode(); };
            trimDoneBtn.Click += delegate { OnTrimDone(); };
            trimCanvas.MouseLeftButtonDown += OnTrimMouseDown;
            trimCanvas.MouseMove += OnTrimMouseMove;
            trimCanvas.MouseLeftButtonUp += OnTrimMouseUp;
            trimCanvas.SizeChanged += delegate { if (trimMode) UpdateTrimLayout(); };

            progressHost.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (isImage) return;
                draggingProgress = true;
                progressHost.CaptureMouse();
                SeekFromMouse(e);
            };
            progressHost.PreviewMouseMove += delegate(object s, MouseEventArgs e)
            {
                if (draggingProgress) SeekFromMouse(e);
            };
            progressHost.PreviewMouseLeftButtonUp += delegate
            {
                draggingProgress = false;
                progressHost.ReleaseMouseCapture();
                HideBubble();
                if (dragRatio >= 0)
                {
                    try
                    {
                        if (usingMpv && mpvPlayer != null)
                        {
                            mpvPlayer.SeekAbsolute(mpvPlayer.GetDuration() * dragRatio);
                        }
                        else if (player.NaturalDuration.HasTimeSpan)
                        {
                            player.Position = TimeSpan.FromMilliseconds(player.NaturalDuration.TimeSpan.TotalMilliseconds * dragRatio);
                        }
                    }
                    catch { }
                }
                dragRatio = -1;
            };


            if (pic != null)
            {
                imageZoomTransform = new ScaleTransform(1, 1);
                imagePanTransform = new TranslateTransform(0, 0);
                imageTransform = new TransformGroup();
                imageTransform.Children.Add(imageZoomTransform);
                imageTransform.Children.Add(imagePanTransform);
                pic.RenderTransformOrigin = new Point(0.5, 0.5);
                pic.RenderTransform = imageTransform;
            }
            if (stage != null)
            {
                imageScrollBars = new AutoHideScrollBars();
                imageScrollBars.ThumbDragged += delegate(bool vertical, double ratio)
                {
                    if (stage == null || pic == null || imagePanTransform == null) return;
                    double s, msx, msy, mpx, mpy;
                    GetImageGeometry(out s, out msx, out msy, out mpx, out mpy);
                    double sx, sy;
                    ImagePanToScreen(out sx, out sy);
                    if (vertical) sy = msy - 2 * msy * ratio;
                    else sx = msx - 2 * msx * ratio;
                    double px, py;
                    ImageScreenToPan(sx, sy, out px, out py);
                    imagePanTransform.X = px;
                    imagePanTransform.Y = py;
                    ClampImagePan();
                    UpdateImageScrollIndicators();
                };
                stage.Children.Add(imageScrollBars);
                audioBox = BuildAudioBox();
                stage.Children.Add(audioBox);
                Grid cp = new Grid();
                cp.Visibility = Visibility.Collapsed;
                cp.IsHitTestVisible = false;
                StackPanel csp = new StackPanel();
                csp.HorizontalAlignment = HorizontalAlignment.Center;
                csp.VerticalAlignment = VerticalAlignment.Center;
                convertText = new TextBlock();
                convertText.Text = "正在转换视频预览…";
                convertText.FontSize = 14;
                convertText.Foreground = new SolidColorBrush(Theme.IsDark ? Color.FromRgb(0xD8, 0xD8, 0xDE) : Color.FromRgb(0x55, 0x55, 0x5C));
                convertText.HorizontalAlignment = HorizontalAlignment.Center;
                convertText.FontFamily = Theme.UiFont;
                convertBar = new ProgressBar();
                convertBar.Width = 280;
                convertBar.Height = 6;
                convertBar.Margin = new Thickness(0, 14, 0, 0);
                convertBar.Minimum = 0;
                convertBar.Maximum = 100;
                csp.Children.Add(convertText);
                csp.Children.Add(convertBar);
                cp.Children.Add(csp);
                stage.Children.Add(cp);
                convertPanel = cp;
                mpvPanel = new System.Windows.Forms.Panel();
                mpvPanel.BackColor = System.Drawing.Color.Black;
                mpvPanel.Dock = System.Windows.Forms.DockStyle.Fill;
                mpvHost = new System.Windows.Forms.Integration.WindowsFormsHost();
                mpvHost.Child = mpvPanel;
                mpvHost.Focusable = false;
                mpvHost.Visibility = Visibility.Collapsed;
                stage.Children.Add(mpvHost);

                // Progress overlay for writing a rotated video back to disk.
                Grid rp = new Grid();
                rp.Visibility = Visibility.Collapsed;
                rp.Background = new SolidColorBrush(Color.FromArgb(0xC8, 0, 0, 0));
                rp.IsHitTestVisible = true;
                Panel.SetZIndex(rp, 200);
                StackPanel rsp = new StackPanel();
                rsp.HorizontalAlignment = HorizontalAlignment.Center;
                rsp.VerticalAlignment = VerticalAlignment.Center;
                rotationText = new TextBlock();
                rotationText.Text = "正在旋转视频…";
                rotationText.FontSize = 15;
                rotationText.Foreground = Brushes.White;
                rotationText.FontFamily = Theme.UiFont;
                rotationText.HorizontalAlignment = HorizontalAlignment.Center;
                rotationBar = new ProgressBar();
                rotationBar.Width = 280;
                rotationBar.Height = 6;
                rotationBar.Margin = new Thickness(0, 14, 0, 0);
                rotationBar.Minimum = 0;
                rotationBar.Maximum = 100;
                rsp.Children.Add(rotationText);
                rsp.Children.Add(rotationBar);
                rp.Children.Add(rsp);
                stage.Children.Add(rp);
                rotationPanel = rp;
                stage.SizeChanged += delegate { if (isImage) ClampImagePan(); };
            }
            textViewer = new TextBox();
            textViewer.Visibility = Visibility.Collapsed;
            textViewer.IsReadOnly = true;
            textViewer.IsReadOnlyCaretVisible = false;
            textViewer.AcceptsReturn = true;
            textViewer.TextWrapping = TextWrapping.Wrap;
            textViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            textViewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            textViewer.BorderThickness = new Thickness(0);
            textViewer.Background = Brushes.White;
            textViewer.Foreground = new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1E));
            textViewer.FontFamily = Theme.UiFont;
            textViewer.FontSize = 14;
            textViewer.Padding = new Thickness(22, 16, 22, 16);
            textViewer.SelectionBrush = new SolidColorBrush(Color.FromArgb(0x66, 0x00, 0x7A, 0xFF));
            textViewer.CaretBrush = textViewer.Foreground;
            textViewer.IsTabStop = false;
            stage.Children.Insert(0, textViewer);
            PreviewMouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                if (!isImage) return;
                if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
                {
                    ApplyImageZoom(e.Delta > 0 ? 1.12 : 1.0 / 1.12);
                }
                else if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
                {
                    PanImageByWheel(e.Delta * 0.4, 0);
                }
                else
                {
                    PanImageByWheel(0, e.Delta * 0.4);
                }
                e.Handled = true;
            };
            if (zoomResetBtn != null)
            {
                zoomResetBtn.Click += delegate
                {
                    imageZoom = 1;
                    if (imageZoomTransform != null)
                    {
                        imageZoomTransform.ScaleX = 1;
                        imageZoomTransform.ScaleY = 1;
                    }
                    if (imagePanTransform != null)
                    {
                        imagePanTransform.X = 0;
                        imagePanTransform.Y = 0;
                    }
                    if (imageScrollBars != null) imageScrollBars.HideNow();
                    zoomResetBtn.Visibility = Visibility.Collapsed;
                };
            }
            if (stage != null)
            {
                stage.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    if (!isImage) return;
                    for (DependencyObject d = e.OriginalSource as DependencyObject; d != null && d != stage; d = VisualTreeHelper.GetParent(d))
                    {
                        if (d is AutoHideScrollBars) return;
                    }
                    draggingImage = true;
                    imageDragStart = e.GetPosition(stage);
                    stage.Cursor = HandCursor.Open;
                    stage.CaptureMouse();
                    UpdateImageScrollIndicators();
                    e.Handled = true;
                };
                stage.MouseMove += delegate(object s, MouseEventArgs e)
                {
                    if (!draggingImage || imagePanTransform == null) return;
                    Point p = e.GetPosition(stage);
                    double adx = (p.X - imageDragStart.X) * 2.2;
                    double ady = (p.Y - imageDragStart.Y) * 2.2;
                    double rot = ((angle % 360) + 360) % 360 * Math.PI / 180.0;
                    double rcos = Math.Cos(rot), rsin = Math.Sin(rot);
                    imagePanTransform.X += adx * rcos + ady * rsin;
                    imagePanTransform.Y += -adx * rsin + ady * rcos;
                    ClampImagePan();
                    imageDragStart = p;
                    UpdateImageScrollIndicators();
                };
                stage.MouseLeftButtonUp += delegate
                {
                    if (!draggingImage) return;
                    draggingImage = false;
                    stage.Cursor = Cursors.Arrow;
                    stage.ReleaseMouseCapture();
                };

                stage.IsManipulationEnabled = true;
                stage.ManipulationDelta += delegate(object s, ManipulationDeltaEventArgs e)
                {
                    if (!isImage) return;
                    double sx = e.DeltaManipulation.Scale.X;
                    if (Math.Abs(sx - 1.0) > 0.0001) ApplyImageZoom(sx);
                    e.Handled = true;
                };
            }

            PreviewKeyDown += OnPreviewKeyDown;

            player.MediaOpened += OnMediaOpened;
            player.MediaFailed += OnMediaFailed;
            player.MediaEnded += OnMediaEnded;

            Closed += delegate
            {
                CancelConvert();
                StopMpv();
                if (timer != null) timer.Stop();
                if (openWatchdog != null) openWatchdog.Stop();
                try { player.Close(); } catch { }
                if (LegacyPreview.Current != null) { try { LegacyPreview.Current.UnloadPreview(); } catch { } LegacyPreview.Current = null; }
                if (selectionTimer != null) { selectionTimer.Stop(); selectionTimer = null; }
                HandOffPendingImageRotation();
                StopImageRotationTimer();
                CancelRotation();
            };

            // Own selection watcher: when the source Explorer window is active (or the pointer is
            // over it), follow the selected file even if the keyboard controller state is out of
            // sync. This makes clicking another file in Explorer switch the preview reliably.
            if (!prewarmMode)
            {
                selectionTimer = new DispatcherTimer(DispatcherPriority.Normal);
                selectionTimer.Interval = TimeSpan.FromMilliseconds(300);
                selectionTimer.Tick += delegate { SyncSelectionFromExplorer(); };
                selectionTimer.Start();
            }

            Activated += delegate { activatedOnce = true; };
            Deactivated += delegate
            {
                if (!activatedOnce || closing || suppressDeactivate || trimMode) return;
                if (IsRotationBusyOrPrompting()) return;
                // Wait a moment before deciding: when the click lands on Explorer the foreground
                // window / cursor state settles a few milliseconds later, and dragging the window
                // (DragMove) can reorder these events. Closing here immediately used to make the
                // preview vanish after a window drag + clicking another file in Explorer.
                DispatcherTimer check = new DispatcherTimer();
                check.Interval = TimeSpan.FromMilliseconds(200);
                check.Tick += delegate
                {
                    check.Stop();
                    if (closing || suppressDeactivate || trimMode || IsActive) return;
                    try
                    {
                        Native.POINT cursor;
                        Native.GetCursorPos(out cursor);
                        Point tl = PointToScreen(new Point(0, 0));
                        Point br = PointToScreen(new Point(ActualWidth, ActualHeight));
                        bool inside = cursor.X >= tl.X && cursor.X <= br.X && cursor.Y >= tl.Y && cursor.Y <= br.Y;
                        if (inside) return;
                        if (explorerWindow != IntPtr.Zero)
                        {
                            if (Native.GetForegroundWindow() == explorerWindow) return;
                            IntPtr under = Native.WindowFromPoint(cursor);
                            if (under != IntPtr.Zero && Native.GetAncestor(under, 2) == explorerWindow) return;
                        }
                    }
                    catch
                    {
                    }
                    RequestClose();
                };
                check.Start();
            };

            MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!isFullscreen) return;
                Point p = e.GetPosition(this);
                FadeBar(header, p.Y < 72);
                FadeBar(footer, p.Y > ActualHeight - 96);
            };

            SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                int pref = Native.DWMWCP_ROUND;
                try { Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int)); } catch { }
                int dark = 1;
                try { Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int)); } catch { }
                IntPtr ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE);
                Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, (IntPtr)(ex.ToInt64() | Native.WS_EX_TOOLWINDOW));
                try
                {
                    HwndSource src = HwndSource.FromHwnd(hwnd);
                    if (src != null) src.AddHook(WndProc);
                }
                catch { }

            };

            // Keep the content filling the window when the user drags an edge to resize it.
            SizeChanged += delegate
            {
                if (rootElement != null && ActualWidth > 0 && ActualHeight > 0)
                {
                    rootElement.Width = ActualWidth;
                    rootElement.Height = ActualHeight;
                }
            };

            PreviewMouseMove += OnWindowMouseMove;
            PreviewMouseLeftButtonDown += OnWindowMouseDown;
            PreviewMouseLeftButtonUp += OnWindowMouseUp;

            MouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                if (isImage) return;
                double v = player.Volume + (e.Delta > 0 ? 0.05 : -0.05);
                player.Volume = Math.Max(0, Math.Min(1, v));
                player.IsMuted = false;
                muted = false;
                UpdateMuteGlyph();
            };
        }

        int GetResizeEdges(Point p)
        {
            const double t = 6;
            int edges = 0;
            if (p.X <= t) edges |= 1;
            if (p.X >= ActualWidth - t) edges |= 2;
            if (p.Y <= t) edges |= 4;
            if (p.Y >= ActualHeight - t) edges |= 8;
            return edges;
        }

        void UpdateResizeCursor(int edges)
        {
            if (edges == 0)
            {
                if (Cursor != null && !isOffice) Cursor = null;
                return;
            }
            bool l = (edges & 1) != 0, r = (edges & 2) != 0, tp = (edges & 4) != 0, b = (edges & 8) != 0;
            if ((l || r) && (tp || b))
            {
                Cursor = (l && tp) || (r && b) ? Cursors.SizeNWSE : Cursors.SizeNESW;
            }
            else if (l || r) Cursor = Cursors.SizeWE;
            else Cursor = Cursors.SizeNS;
        }

        void OnWindowMouseMove(object sender, MouseEventArgs e)
        {
            if (isFullscreen) return;
            if (resizingWindow)
            {
                Point cur = PointToScreen(e.GetPosition(this));
                double dpi = GetDpiScale();
                double dx = (cur.X - resizeStartScreen.X) / dpi;
                double dy = (cur.Y - resizeStartScreen.Y) / dpi;
                double l = resizeStartRect.Left, t = resizeStartRect.Top;
                double w = resizeStartRect.Width, h = resizeStartRect.Height;
                if ((resizeEdges & 1) != 0) { l = resizeStartRect.Left + dx; w = resizeStartRect.Width - dx; }
                if ((resizeEdges & 2) != 0) { w = resizeStartRect.Width + dx; }
                if ((resizeEdges & 4) != 0) { t = resizeStartRect.Top + dy; h = resizeStartRect.Height - dy; }
                if ((resizeEdges & 8) != 0) { h = resizeStartRect.Height + dy; }
                if (w < 360) { w = 360; if ((resizeEdges & 1) != 0) l = resizeStartRect.Left + resizeStartRect.Width - 360; }
                if (h < 260) { h = 260; if ((resizeEdges & 4) != 0) t = resizeStartRect.Top + resizeStartRect.Height - 260; }
                if (resizeAspectLocked && resizeAspect > 0.0001)
                {
                    bool hasH = (resizeEdges & 3) != 0;
                    bool hasV = (resizeEdges & 12) != 0;
                    bool useWidth = hasH && (!hasV || Math.Abs(dx) >= Math.Abs(dy));
                    double cw, ch;
                    if (useWidth)
                    {
                        cw = w;
                        ch = cw / resizeAspect + resizeChromeH;
                        if (ch < 260) { ch = 260; cw = (ch - resizeChromeH) * resizeAspect; }
                        if (cw < 360) { cw = 360; ch = cw / resizeAspect + resizeChromeH; }
                    }
                    else
                    {
                        ch = h;
                        cw = (ch - resizeChromeH) * resizeAspect;
                        if (cw < 360) { cw = 360; ch = cw / resizeAspect + resizeChromeH; }
                        if (ch < 260) { ch = 260; cw = (ch - resizeChromeH) * resizeAspect; }
                    }
                    if ((resizeEdges & 1) != 0) l = resizeStartRect.Right - cw;
                    if ((resizeEdges & 4) != 0) t = resizeStartRect.Bottom - ch;
                    w = cw;
                    h = ch;
                }
                Left = l; Top = t; Width = w; Height = h;
                e.Handled = true;
                return;
            }
            if (e.OriginalSource is Button) { return; }
            UpdateResizeCursor(GetResizeEdges(e.GetPosition(this)));
        }

        bool TryGetContentAspect(out double aspect)
        {
            aspect = 0;
            try
            {
                double w = 0, h = 0;
                if (isImage)
                {
                    BitmapSource bs = pic != null ? pic.Source as BitmapSource : null;
                    if (bs != null) { w = bs.PixelWidth; h = bs.PixelHeight; }
                }
                else if (!isAudio && !isOffice && !isText)
                {
                    w = mediaNaturalW;
                    h = mediaNaturalH;
                }
                if (w <= 0 || h <= 0) return false;
                double a = ((angle % 360) + 360) % 360;
                if (a == 90 || a == 270) { double t = w; w = h; h = t; }
                aspect = w / h;
                return aspect > 0.0001;
            }
            catch { return false; }
        }

        void OnWindowMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (isFullscreen) return;
            resizeEdges = GetResizeEdges(e.GetPosition(this));
            if (resizeEdges == 0) return;
            resizingWindow = true;
            resizeStartScreen = PointToScreen(e.GetPosition(this));
            resizeStartRect = new Rect(Left, Top, Width, Height);
            resizeAspectLocked = false;
            resizeAspect = 0;
            resizeChromeH = 0;
            if (isImage || (!isAudio && !isOffice && !isText))
            {
                double aspect;
                if (TryGetContentAspect(out aspect))
                {
                    resizeAspectLocked = true;
                    resizeAspect = aspect;
                    resizeChromeH = Math.Max(0, ActualHeight - (stage != null ? stage.ActualHeight : ActualHeight));
                }
            }
            CaptureMouse();
            e.Handled = true;
        }

        void OnWindowMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!resizingWindow) return;
            resizingWindow = false;
            ReleaseMouseCapture();
            Cursor = null;
            e.Handled = true;
        }

        IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == 0x020E)
            {
                int delta = (short)((wParam.ToInt64() >> 16) & 0xFFFF);
                if (delta != 0)
                {
                    if (isImage)
                    {
                        PanImageByWheel(-delta * 0.4, 0);
                        handled = true;
                    }
                    else if (ScrollOfficeHorizontally(delta * 0.4))
                    {
                        handled = true;
                    }
                }
            }
            return IntPtr.Zero;
        }

        bool ScrollOfficeHorizontally(double amount)
        {
            try
            {
                if (officeScroll == null || officeScroll.Content == null || officeScroll.Visibility != Visibility.Visible) return false;
                OfficeFlowViewer flow = officeScroll.Content as OfficeFlowViewer;
                if (flow != null) { flow.ScrollHorizontalByWheel(amount); return true; }
                OfficeXpsViewer xps = officeScroll.Content as OfficeXpsViewer;
                if (xps != null) { xps.ScrollHorizontalByWheel(amount); return true; }
                OfficePageViewer page = officeScroll.Content as OfficePageViewer;
                if (page != null) { page.ScrollHorizontalByWheel(amount); return true; }
            }
            catch { }
            return false;
        }

        void e_RightRotate()
        {
            Rotate(-90);
        }

        void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (rotationInProgress && e.Key != Key.Escape && e.Key != Key.Space)
            {
                e.Handled = true;
                return;
            }
            if (IsWordMode && (e.Key == Key.Left || e.Key == Key.Right || e.Key == Key.Up || e.Key == Key.Down))
            {
                e.Handled = true;
                NavigateArrow((e.Key == Key.Right || e.Key == Key.Down) ? 1 : -1, 0);
                return;
            }
            if (isOffice && officeScroll != null && officeScroll.Content is OfficeFlowViewer)
            {
                OfficeFlowViewer fv = (OfficeFlowViewer)officeScroll.Content;
                if (e.Key == Key.PageDown || e.Key == Key.Right || e.Key == Key.Down)
                {
                    e.Handled = true;
                    fv.NextPage();
                    return;
                }
                if (e.Key == Key.PageUp || e.Key == Key.Left || e.Key == Key.Up)
                {
                    e.Handled = true;
                    fv.PreviousPage();
                    return;
                }
            }
            if (isOffice && officeScroll != null && officeScroll.Content is OfficeXpsViewer)
            {
                OfficeXpsViewer xv = (OfficeXpsViewer)officeScroll.Content;
                if (e.Key == Key.PageDown || e.Key == Key.Right || e.Key == Key.Down)
                {
                    e.Handled = true;
                    xv.NextPage();
                    return;
                }
                if (e.Key == Key.PageUp || e.Key == Key.Left || e.Key == Key.Up)
                {
                    e.Handled = true;
                    xv.PreviousPage();
                    return;
                }
            }
            if (isOffice && officeViewer != null)
            {
                try
                {
                    if (e.Key == Key.PageDown || e.Key == Key.Right || e.Key == Key.Down)
                    {
                        e.Handled = true;
                        officeViewer.NextPage();
                        return;
                    }
                    if (e.Key == Key.PageUp || e.Key == Key.Left || e.Key == Key.Up)
                    {
                        e.Handled = true;
                        officeViewer.PreviousPage();
                        return;
                    }
                }
                catch
                {
                }
            }
            if (e.Key != Key.Space && e.Key != Key.Escape) Log.Write("key: " + e.Key + " repeat=" + e.IsRepeat);
            switch (e.Key)
            {
                case Key.Escape:
                    e.Handled = true;
                    if (isFullscreen) { ToggleFullscreen(); break; }
                    RequestClose();
                    break;
                case Key.Space:
                    e.Handled = true;
                    RequestClose();
                    break;
                case Key.R:
                    e.Handled = true;
                    Rotate((Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? -90 : 90);
                    break;
                case Key.Left:
                    e.Handled = true;
                    if (isImage) NavigateGrid(-1, 0); else SeekBy(-seekStep);
                    break;
                case Key.Right:
                    e.Handled = true;
                    if (isImage) NavigateGrid(1, 0); else SeekBy(seekStep);
                    break;
                case Key.Up:
                    if (isImage) { e.Handled = true; NavigateGrid(0, -1); break; }
                    e.Handled = true;
                    player.Volume = Math.Min(1, player.Volume + 0.1);
                    player.IsMuted = false;
                    muted = false;
                    UpdateMuteGlyph();
                    break;
                case Key.Down:
                    if (isImage) { e.Handled = true; NavigateGrid(0, 1); break; }
                    e.Handled = true;
                    player.Volume = Math.Max(0, player.Volume - 0.1);
                    player.IsMuted = false;
                    muted = false;
                    UpdateMuteGlyph();
                    break;
                case Key.M:
                    if (isImage) break;
                    e.Handled = true;
                    ToggleMute();
                    break;

            }
        }

        void BeginArrowHold(bool right)
        {
            arrowRight = right;
            arrowDownTick = Environment.TickCount;
            arrowHolding = false;
            if (arrowTimer != null) arrowTimer.Stop();
            arrowTimer = new DispatcherTimer(DispatcherPriority.Normal);
            arrowTimer.Interval = TimeSpan.FromMilliseconds(110);
            arrowTimer.Tick += delegate
            {
                if (Keyboard.IsKeyDown(arrowRight ? Key.Right : Key.Left))
                {
                    if (!arrowHolding && Environment.TickCount - arrowDownTick > 280)
                    {
                        arrowHolding = true;
                        if (arrowRight)
                        {
                            try { player.SpeedRatio = 2.0; player.Play(); isPlaying = true; UpdatePlayGlyph(); } catch { }
                        }
                        Log.Write("arrow hold: start " + (arrowRight ? "ff" : "rew") + " 2x");
                    }
                    if (arrowHolding && !arrowRight)
                    {
                        SeekBy(-0.22);
                    }
                }
                else
                {
                    arrowTimer.Stop();
                    if (arrowHolding)
                    {
                        arrowHolding = false;
                        try { player.SpeedRatio = 1.0; } catch { }
                        Log.Write("arrow hold: stop");
                    }
                    else if (Environment.TickCount - arrowDownTick < 280)
                    {
                        SeekBy(arrowRight ? seekStep : -seekStep);
                    }
                }
            };
            arrowTimer.Start();
        }

        void Step(int delta)
        {
            if (items.Count <= 1) return;
            int next = (index + delta + items.Count) % items.Count;
            LoadItem(next);
        }

        void LoadItem(int i)
        {
            CancelConvert();
            StopImageRotationTimer();
            officeGeneration++;
            if (imageScrollBars != null) imageScrollBars.HideNow();
            index = i;
            VideoItem item = items[index];
            isImage = AppInfo.IsImage(item.Path);
            isOffice = AppInfo.IsOffice(item.Path);
            isAudio = AppInfo.IsAudio(item.Path);
            isText = AppInfo.IsText(item.Path);
            triedConverted = false;
            convertFailed = false;
            triedMpv = false;
            StopMpv();
            if ((isImage || IsWordMode) && gridItems == null && items.Count == 1)
            {
                SetupImageGrid();
                item = items[index];
                isImage = AppInfo.IsImage(item.Path);
            }
            angle = 0;
            ApplyRotation();

            mediaOpened = false;
            openRetries = 0;
            try { player.Stop(); } catch { }
            try { player.Close(); } catch { }

            errorPanel.Visibility = Visibility.Collapsed;
            pic.Source = null;

            if (isAudio)
                LoadAudio(item);
            else if (isOffice)
                LoadOffice(item);
            else if (isImage)
                LoadImage(item);
            else if (isText)
                LoadText(item);
            else
                LoadVideo(item);

            UpdateHeader();
            UpdateChrome();
        }

        void LoadVideo(VideoItem item)
        {
            if (textViewer != null) textViewer.Visibility = Visibility.Collapsed;
            ApplyAudioBackdrop(false);
            int preW = 0, preH = 0;
            try { ShellContext.GetMediaSize(item.Path, out preW, out preH); } catch { }
            ApplyVideoOrientation(preW, preH);
            footerRow.Height = new GridLength(58);
        if (footer != null) footer.Visibility = Visibility.Visible;
            officeViewer = null;
            officeScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            officeScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            officeScroll.Visibility = Visibility.Collapsed;
            officeScroll.Background = Brushes.Transparent;
            loadingText.Visibility = Visibility.Visible;
            videoBox.Visibility = Visibility.Visible;
            videoBox.Opacity = 1;
            imageBox.Visibility = Visibility.Collapsed;
            videoControls.Visibility = Visibility.Visible;
            imageInfo.Visibility = Visibility.Collapsed;
            trimBtn.Visibility = Visibility.Visible;
            playBtn.Visibility = Visibility.Visible;
            muteBtn.Visibility = Visibility.Visible;

            if (audioBox != null) audioBox.Visibility = Visibility.Collapsed;
            seekStep = 10;
            UpdateSeekButtons(10);
            if (rotateBtn != null) rotateBtn.Visibility = Visibility.Visible;
            if (fullscreenBtn != null) fullscreenBtn.Visibility = Visibility.Visible;
            ApplyVideoLook();
            if (LooksLikeAv1(item.Path) && MpvPlayer.IsAvailable)
            {
                if (StartMpv(item.Path)) return;
            }
            player.Source = new Uri(item.Path);
            player.Position = TimeSpan.Zero;
            isPlaying = true;
            UpdatePlayGlyph();
            if (IsLoaded)
            {
                player.Play();
                Log.Write("LoadVideo play: " + item.Path);
                StartOpenWatchdog();
            }
        }

        static byte[] BuildSilentWav()
        {
            int sr = 8000;
            int dataLen = sr; // 0.5 s, 16-bit mono silence
            using (System.IO.MemoryStream ms = new System.IO.MemoryStream())
            using (System.IO.BinaryWriter w = new System.IO.BinaryWriter(ms))
            {
                w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
                w.Write(36 + dataLen);
                w.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
                w.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
                w.Write(16);
                w.Write((short)1);
                w.Write((short)1);
                w.Write(sr);
                w.Write(sr * 2);
                w.Write((short)2);
                w.Write((short)16);
                w.Write(System.Text.Encoding.ASCII.GetBytes("data"));
                w.Write(dataLen);
                w.Write(new byte[dataLen]);
                w.Flush();
                return ms.ToArray();
            }
        }

        void StartAudioPrewarm()
        {
            try
            {
                string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QuickLook");
                System.IO.Directory.CreateDirectory(dir);
                string wav = System.IO.Path.Combine(dir, "prewarm-silence.wav");
                if (!System.IO.File.Exists(wav)) System.IO.File.WriteAllBytes(wav, BuildSilentWav());
                player.IsMuted = true;
                player.Volume = 0;
                player.Source = new Uri(wav);
                player.Play();
                Log.Write("audio prewarm: " + wav);
            }
            catch (Exception ex)
            {
                Log.Write("audio prewarm failed: " + ex.Message);
            }
        }

        void ResetAudioArt()
        {
            if (audioArt == null) return;
            audioArt.Background = audioArtFallback;
            if (audioNote != null) audioNote.Visibility = Visibility.Visible;
        }

        void ShowAudioCover(System.Windows.Media.Imaging.BitmapSource cover)
        {
            if (audioArt == null || cover == null) return;
            ImageBrush brush = new ImageBrush(cover);
            brush.Stretch = Stretch.UniformToFill;
            audioArt.Background = brush;
            if (audioNote != null) audioNote.Visibility = Visibility.Collapsed;
        }

        static string ConvertCacheDir()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QuickLook", "cache");
        }

        string GetConvertCachePath(string source)
        {
            try
            {
                FileInfo fi = new FileInfo(source);
                string key = source.ToLowerInvariant() + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks + "|v2";
                using (System.Security.Cryptography.SHA1 sha = System.Security.Cryptography.SHA1.Create())
                {
                    byte[] h = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(key));
                    return Path.Combine(ConvertCacheDir(), "conv_" + BitConverter.ToString(h).Replace("-", "").Substring(0, 16) + ".mp4");
                }
            }
            catch
            {
                return null;
            }
        }

        static void PruneConvertCache(string dir)
        {
            try
            {
                foreach (string f in Directory.GetFiles(dir, "conv_*.mp4"))
                {
                    FileInfo fi = new FileInfo(f);
                    if ((DateTime.UtcNow - fi.LastWriteTimeUtc).TotalDays > 30)
                    {
                        try { fi.Delete(); } catch { }
                    }
                }
            }
            catch
            {
            }
        }

        bool TryConvertFallback()
        {
            if (isAudio || triedConverted) return false;
            string ffmpeg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "ffmpeg.exe");
            if (!File.Exists(ffmpeg)) return false;
            if (items.Count <= index) return false;
            string src = items[index].Path;
            string cache = GetConvertCachePath(src);
            if (cache == null) return false;
            try
            {
                if (File.Exists(cache) && new FileInfo(cache).Length > 4096)
                {
                    StartConvertedPlayback(cache);
                    return true;
                }
                if (converting) return true;
                StartConvert(src, ffmpeg, cache);
                return true;
            }
            catch (Exception ex)
            {
                converting = false;
                convertFailed = true;
                Log.Write("convert fallback failed: " + ex.Message);
                return false;
            }
        }

        void StartConvertedPlayback(string cachePath)
        {
            triedConverted = true;
            errorPanel.Visibility = Visibility.Collapsed;
            if (convertPanel != null) convertPanel.Visibility = Visibility.Collapsed;
            loadingText.Visibility = Visibility.Visible;
            try { player.Stop(); } catch { }
            player.Source = new Uri(cachePath);
            player.Position = TimeSpan.Zero;
            isPlaying = true;
            mediaOpened = false;
            openRetries = 0;
            UpdatePlayGlyph();
            player.Play();
            StartOpenWatchdog();
            Log.Write("converted playback: " + cachePath);
        }

        void StartConvert(string source, string ffmpeg, string cachePath, bool forceCpu = false)
        {
            string dir = ConvertCacheDir();
            Directory.CreateDirectory(dir);
            string temp = cachePath + ".part";
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            PruneConvertCache(dir);
            convertTotal = Filmstrip.GetDuration(source);
            convertPanel.Visibility = Visibility.Visible;
            errorPanel.Visibility = Visibility.Collapsed;
            loadingText.Visibility = Visibility.Collapsed;
            videoBox.Visibility = Visibility.Collapsed;
            convertBar.IsIndeterminate = convertTotal <= 0.5;
            convertBar.Value = 0;
            convertText.Text = "\u6B63\u5728\u8F6C\u6362\u89C6\u9891\u9884\u89C8\u2026";
            convertTempPath = temp;
            convertFinalPath = cachePath;
            convertSourcePath = source;
            converting = true;
            convertFailed = false;
            int gen = ++convertGeneration;
            string gpu = forceCpu ? null : GpuAcceleration.ResolveEncoder(ffmpeg);
            string videoArgs = gpu != null ? GpuAcceleration.EncoderOptions(gpu) : "-c:v libx264 -preset ultrafast -crf 28";
            bool usedGpu = gpu != null;
            string args = "-hide_banner -loglevel error -nostdin -y -progress pipe:1 -i \"" + source +
                "\" -vf \"scale=-2:720\" " + videoArgs + " -c:a aac -b:a 128k -f mp4 -movflags +faststart \"" + temp + "\"";
            ProcessStartInfo psi = new ProcessStartInfo(ffmpeg, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            Process p = new Process();
            p.StartInfo = psi;
            p.EnableRaisingEvents = true;
            p.OutputDataReceived += delegate(object s, DataReceivedEventArgs a)
            {
                if (a.Data == null) return;
                string line = a.Data.Trim();
                if (!line.StartsWith("out_time_ms=") && !line.StartsWith("out_time_us=")) return;
                long us;
                if (!long.TryParse(line.Substring(line.IndexOf('=') + 1), out us) || us <= 0) return;
                double sec = us / 1000000.0;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (gen != convertGeneration || convertTotal <= 0.5) return;
                    double pct = Math.Max(0, Math.Min(99, sec / convertTotal * 100));
                    convertBar.IsIndeterminate = false;
                    convertBar.Value = pct;
                    convertText.Text = "\u6B63\u5728\u8F6C\u6362\u89C6\u9891\u9884\u89C8\u2026 " + (int)pct + "%";
                }));
            };
            p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs a)
            {
                if (a.Data != null) Log.Write("convert: " + a.Data);
            };
            p.Exited += delegate
            {
                int code = -1;
                try { code = p.ExitCode; } catch { }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (gen != convertGeneration) return;
                    if (code != 0 && usedGpu)
                    {
                        Log.Write("convert gpu failed, retrying on cpu: " + source);
                        StartConvert(source, ffmpeg, cachePath, true);
                        return;
                    }
                    OnConvertExited(gen, code, temp, cachePath, source);
                }));
            };
            convertProcess = p;
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            Log.Write("convert start (" + Math.Round(convertTotal) + "s, encoder=" + (gpu == null ? "cpu/libx264" : gpu) + "): " + source);
        }

        void OnConvertExited(int gen, int code, string temp, string cachePath, string source)
        {
            if (gen != convertGeneration) return;
            converting = false;
            convertProcess = null;
            bool ok = false;
            try
            {
                if (code == 0 && File.Exists(temp) && new FileInfo(temp).Length > 4096)
                {
                    if (File.Exists(cachePath)) File.Delete(cachePath);
                    File.Move(temp, cachePath);
                    ok = true;
                }
            }
            catch (Exception ex)
            {
                Log.Write("convert finalize failed: " + ex.Message);
            }
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            if (convertPanel != null) convertPanel.Visibility = Visibility.Collapsed;
            if (ok)
            {
                Log.Write("convert done: " + cachePath);
                if (!closing && !isAudio && items.Count > index && items[index].Path == source)
                {
                    StartConvertedPlayback(cachePath);
                }
            }
            else
            {
                convertFailed = true;
                Log.Write("convert failed (exit " + code + ") for " + source);
                errorPanel.Visibility = Visibility.Visible;
                errorDetail.Text = (items.Count > index ? items[index].Name : "") + "\n\n\u89C6\u9891\u7F16\u7801\u4E0D\u53D7\u652F\u6301\uFF08\u5982 AV1\uFF09\uFF0C\u81EA\u52A8\u8F6C\u7801\u9884\u89C8\u5931\u8D25\u3002\u8BF7\u7528\u9ED8\u8BA4\u5E94\u7528\u6253\u5F00\u3002";
                isPlaying = false;
                UpdatePlayGlyph();
                UpdateHeader();
            }
        }

        void CancelConvert()
        {
            convertGeneration++;
            converting = false;
            Process p = convertProcess;
            convertProcess = null;
            if (p != null)
            {
                try { if (!p.HasExited) p.Kill(); } catch { }
                try { p.Dispose(); } catch { }
            }
            if (convertPanel != null) convertPanel.Visibility = Visibility.Collapsed;
            string tmp = convertTempPath;
            convertTempPath = null;
            if (!string.IsNullOrEmpty(tmp))
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
            convertSourcePath = null;
        }

        void ApplyVideoOrientation(int w, int h)
        {
            mediaNaturalW = w;
            mediaNaturalH = h;
            RefreshPortraitButtons();
        }

        void RefreshPortraitButtons()
        {
            if (back10Btn == null || fwd10Btn == null) return;
            if (isImage || isAudio || isOffice || isText)
            {
                back10Btn.Visibility = Visibility.Visible;
                fwd10Btn.Visibility = Visibility.Visible;
                return;
            }
            int w = mediaNaturalW, h = mediaNaturalH;
            double a = ((angle % 360) + 360) % 360;
            if (a == 90 || a == 270) { int t = w; w = h; h = t; }
            bool portrait = w > 0 && h > 0 && h > w;
            back10Btn.Visibility = portrait ? Visibility.Collapsed : Visibility.Visible;
            fwd10Btn.Visibility = portrait ? Visibility.Collapsed : Visibility.Visible;
        }

        Brush BuildFrostedBackdrop()
        {
            LinearGradientBrush b = new LinearGradientBrush();
            b.StartPoint = new Point(0, 0);
            b.EndPoint = new Point(1, 1);
            if (Theme.IsDark)
            {
                b.GradientStops.Add(new GradientStop(Color.FromRgb(0x2C, 0x2C, 0x35), 0));
                b.GradientStops.Add(new GradientStop(Color.FromRgb(0x22, 0x22, 0x28), 0.55));
                b.GradientStops.Add(new GradientStop(Color.FromRgb(0x1A, 0x1A, 0x1F), 1));
            }
            else
            {
                b.GradientStops.Add(new GradientStop(Color.FromRgb(0xF8, 0xF9, 0xFC), 0));
                b.GradientStops.Add(new GradientStop(Color.FromRgb(0xEF, 0xF1, 0xF6), 0.55));
                b.GradientStops.Add(new GradientStop(Color.FromRgb(0xE7, 0xEA, 0xF0), 1));
            }
            return b;
        }

        void ApplyAudioBackdrop(bool audioMode)
        {
            try
            {
                if (glassBg != null) glassBg.Visibility = audioMode ? Visibility.Collapsed : Visibility.Visible;
                if (glassVeil != null)
                {
                    glassVeil.Background = audioMode ? BuildFrostedBackdrop() : new SolidColorBrush(Theme.IsDark ? Color.FromArgb(0xC2, 0x17, 0x17, 0x19) : Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF));
                }
            }
            catch { }
        }

        static bool LooksLikeAv1(string path)
        {
            try
            {
                using (FileStream fs = File.OpenRead(path))
                {
                    int len = (int)Math.Min(4 * 1024 * 1024, fs.Length);
                    byte[] buf = new byte[len];
                    int read = 0;
                    while (read < len)
                    {
                        int n = fs.Read(buf, read, len - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    string s = System.Text.Encoding.ASCII.GetString(buf, 0, read);
                    return s.IndexOf("av01", StringComparison.Ordinal) >= 0
                        || s.IndexOf("V_AV1", StringComparison.Ordinal) >= 0;
                }
            }
            catch
            {
                return false;
            }
        }

        bool TryMpvFallback()
        {
            if (isAudio || triedMpv || items.Count <= index) return false;
            return StartMpv(items[index].Path);
        }

        bool StartMpv(string path)
        {
            if (mpvPlayer != null) StopMpv();
            if (!MpvPlayer.IsAvailable || mpvHost == null || mpvPanel == null) return false;
            triedMpv = true;
            try
            {
                mpvHost.Visibility = Visibility.Collapsed;
                mpvHost.UpdateLayout();
                IntPtr hwnd = mpvPanel.Handle;
                mpvPlayer = new MpvPlayer(hwnd, path);
                usingMpv = true;
                mpvLoaded = false;
                mpvStartTick = Environment.TickCount;
                videoBox.Visibility = Visibility.Collapsed;
                if (audioBox != null) audioBox.Visibility = Visibility.Collapsed;
                errorPanel.Visibility = Visibility.Collapsed;
                if (convertPanel != null) convertPanel.Visibility = Visibility.Collapsed;
                if (trimBtn != null) trimBtn.Visibility = Visibility.Collapsed;
                if (rotateBtn != null) rotateBtn.Visibility = Visibility.Collapsed;
                if (loadingText != null) loadingText.Visibility = Visibility.Visible;
                Log.Write("mpv start: " + path);
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("mpv start failed: " + ex.Message);
                StopMpv();
                return false;
            }
        }

        void StopMpv()
        {
            if (mpvPlayer != null)
            {
                try { mpvPlayer.Dispose(); } catch { }
                mpvPlayer = null;
            }
            usingMpv = false;
            mpvLoaded = false;
            if (mpvHost != null) mpvHost.Visibility = Visibility.Collapsed;
        }

        void OnMpvLoaded()
        {
            mediaOpened = true;
            loadingText.Visibility = Visibility.Collapsed;
            errorPanel.Visibility = Visibility.Collapsed;
            videoBox.Visibility = Visibility.Collapsed;
            if (audioBox != null) audioBox.Visibility = Visibility.Collapsed;
            mpvHost.Visibility = Visibility.Visible;
            if (trimBtn != null) trimBtn.Visibility = Visibility.Collapsed;
            if (rotateBtn != null) rotateBtn.Visibility = Visibility.Collapsed;
            isPlaying = true;
            UpdatePlayGlyph();
            int w, h;
            mpvPlayer.GetVideoSize(out w, out h);
            ApplyVideoOrientation(w, h);
            Log.Write("mpv opened: " + w + "x" + h);
            if (w > 0 && h > 0) AdjustWindowSize(w, h);
            UpdateHeader();
            UpdateProgress();
        }

        void OnMpvLoadFailed()
        {
            Log.Write("mpv load failed or timed out");
            StopMpv();
            if (TryConvertFallback()) return;
            errorPanel.Visibility = Visibility.Visible;
            errorDetail.Text = (items.Count > index ? items[index].Name : "")
                + "\n\n\u89C6\u9891\u7F16\u7801\u4E0D\u53D7\u652F\u6301\uFF08\u5982 AV1\uFF09\uFF0C\u76F4\u63A5\u64AD\u653E\u548C\u81EA\u52A8\u8F6C\u7801\u90FD\u5931\u8D25\u4E86\u3002\u8BF7\u7528\u9ED8\u8BA4\u5E94\u7528\u6253\u5F00\u3002";
            isPlaying = false;
            UpdatePlayGlyph();
            UpdateHeader();
        }

        Grid BuildAudioBox()
        {
            Grid box = new Grid();
            box.Visibility = Visibility.Collapsed;
            box.HorizontalAlignment = HorizontalAlignment.Stretch;
            box.VerticalAlignment = VerticalAlignment.Center;
            box.Margin = new Thickness(40, 0, 24, 0);
            box.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            box.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
            Border art = new Border();
            art.Width = 190;
            art.Height = 190;
            art.CornerRadius = new CornerRadius(20);
            art.HorizontalAlignment = HorizontalAlignment.Left;
            art.VerticalAlignment = VerticalAlignment.Center;
            LinearGradientBrush gb = new LinearGradientBrush();
            gb.StartPoint = new Point(0, 0);
            gb.EndPoint = new Point(1, 1);
            if (Theme.IsDark)
            {
                gb.GradientStops.Add(new GradientStop(Color.FromRgb(0x36, 0x36, 0x3E), 0));
                gb.GradientStops.Add(new GradientStop(Color.FromRgb(0x2C, 0x2C, 0x33), 1));
            }
            else
            {
                gb.GradientStops.Add(new GradientStop(Color.FromRgb(0xF6, 0xF6, 0xF9), 0));
                gb.GradientStops.Add(new GradientStop(Color.FromRgb(0xEB, 0xEB, 0xF0), 1));
            }
            art.Background = gb;
            audioArt = art;
            audioArtFallback = gb;
            TextBlock note = new TextBlock();
            note.Text = "\u266B";
            note.FontFamily = new FontFamily("Segoe UI Symbol");
            note.FontSize = 88;
            note.Foreground = new SolidColorBrush(Theme.IsDark ? Color.FromRgb(0x7C, 0x7C, 0x86) : Color.FromRgb(0xC4, 0xC4, 0xCC));
            note.HorizontalAlignment = HorizontalAlignment.Center;
            note.VerticalAlignment = VerticalAlignment.Center;
            note.Margin = new Thickness(0, 0, 0, 8);
            audioNote = note;
            art.Child = note;
            Grid.SetColumn(art, 0);
            box.Children.Add(art);
            audioDurationText = new TextBlock();
            audioDurationText.Text = "\u65F6\u95F4\uFF1A--:--";
            audioDurationText.FontFamily = Theme.UiFont;
            audioDurationText.FontSize = 19;
            audioDurationText.Foreground = new SolidColorBrush(Theme.IsDark ? Color.FromRgb(0xE0, 0xE0, 0xE6) : Color.FromRgb(0x55, 0x55, 0x5C));
            audioDurationText.VerticalAlignment = VerticalAlignment.Center;
            audioDurationText.HorizontalAlignment = HorizontalAlignment.Left;
            audioDurationText.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(audioDurationText, 1);
            box.Children.Add(audioDurationText);
            return box;
        }
        void ApplyAudioLook()
        {
            if (footer == null) return;
            footerRow.Height = new GridLength(74);
            footer.Visibility = Visibility.Visible;
            footer.Margin = new Thickness(18, 0, 18, 10);
            footer.CornerRadius = new CornerRadius(23);
            footer.BorderThickness = new Thickness(0);
            footer.BorderBrush = Brushes.Transparent;
            footer.Background = new SolidColorBrush(Theme.IsDark
                ? Color.FromArgb(0xB8, 0x3C, 0x3C, 0x44)
                : Color.FromArgb(0xB8, 0x9B, 0x9B, 0xA2));
            if (videoControls != null) videoControls.Margin = new Thickness(6, 0, 6, 0);
            if (playBtn != null) playBtn.Foreground = Brushes.White;
            if (back10Btn != null) back10Btn.Foreground = Brushes.White;
            if (fwd10Btn != null) fwd10Btn.Foreground = Brushes.White;
            if (muteBtn != null) muteBtn.Foreground = Brushes.White;
            if (timeText != null) timeText.Foreground = new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6));
            if (trackBg != null) trackBg.Background = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF));
            if (trackFill != null) trackFill.Background = Brushes.White;
            if (trackThumb != null) trackThumb.Background = Brushes.White;
        }
        void ApplyVideoLook()
        {
            if (footer == null) return;
            footer.Margin = new Thickness(0);
            footer.CornerRadius = new CornerRadius(0);
            footer.BorderThickness = new Thickness(0, 1, 0, 0);
            footer.BorderBrush = new SolidColorBrush(Color.FromArgb(0x1A, 0x00, 0x00, 0x00));
            if (videoControls != null) videoControls.Margin = new Thickness(0);
            SetOfficeChrome(false);
            if (playBtn != null) playBtn.ClearValue(Control.ForegroundProperty);
            if (back10Btn != null) back10Btn.ClearValue(Control.ForegroundProperty);
            if (fwd10Btn != null) fwd10Btn.ClearValue(Control.ForegroundProperty);
            if (muteBtn != null) muteBtn.ClearValue(Control.ForegroundProperty);
            if (timeText != null) timeText.Foreground = new SolidColorBrush(Color.FromRgb(0x63, 0x63, 0x66));
            if (trackBg != null) trackBg.Background = new SolidColorBrush(Color.FromRgb(0xC7, 0xC7, 0xCC));
            if (trackFill != null) trackFill.Background = new SolidColorBrush(Color.FromRgb(0x2C, 0x2C, 0x2E));
            if (trackThumb != null) trackThumb.Background = new SolidColorBrush(Color.FromRgb(0x2C, 0x2C, 0x2E));
        }
        void UpdateSeekButtons(int seconds)
        {
            if (back10Label != null) back10Label.Text = seconds.ToString();
            if (fwd10Label != null) fwd10Label.Text = seconds.ToString();
            if (back10Btn != null) back10Btn.ToolTip = "\u540E\u9000 " + seconds + " \u79D2";
            if (fwd10Btn != null) fwd10Btn.ToolTip = "\u524D\u8FDB " + seconds + " \u79D2";
        }
        void LoadAudio(VideoItem item)
        {
            if (textViewer != null) textViewer.Visibility = Visibility.Collapsed;
            ApplyAudioBackdrop(true);
            footerRow.Height = new GridLength(58);
            if (footer != null) footer.Visibility = Visibility.Visible;
            officeViewer = null;
            officeScroll.Visibility = Visibility.Collapsed;
            officeScroll.Background = Brushes.Transparent;
            loadingText.Visibility = Visibility.Collapsed;
            videoBox.Visibility = Visibility.Visible;
            videoBox.Opacity = 0;
            imageBox.Visibility = Visibility.Collapsed;
            videoControls.Visibility = Visibility.Visible;
            imageInfo.Visibility = Visibility.Collapsed;
            if (audioBox != null) audioBox.Visibility = Visibility.Visible;
            if (trimBtn != null) trimBtn.Visibility = Visibility.Collapsed;
            if (rotateBtn != null) rotateBtn.Visibility = Visibility.Collapsed;
            if (playBtn != null) playBtn.Visibility = Visibility.Visible;
            if (back10Btn != null) back10Btn.Visibility = Visibility.Visible;
            if (fwd10Btn != null) fwd10Btn.Visibility = Visibility.Visible;
            if (muteBtn != null) muteBtn.Visibility = Visibility.Visible;
            if (fullscreenBtn != null) fullscreenBtn.Visibility = Visibility.Collapsed;
            SetOfficeChrome(false);
            ApplyVideoLook();
            seekStep = 15;
            UpdateSeekButtons(15);
            if (audioDurationText != null) audioDurationText.Text = "\u65F6\u95F4\uFF1A--:--";
            ResetAudioArt();
            string coverPath = item.Path;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                System.Windows.Media.Imaging.BitmapSource cover = ShellContext.GetCoverArt(coverPath, 512);
                if (cover == null) return;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (isAudio && items.Count > index && items[index].Path == coverPath)
                    {
                        ShowAudioCover(cover);
                    }
                }));
            });
            player.Source = new Uri(item.Path);
            player.Position = TimeSpan.Zero;
            isPlaying = true;
            UpdatePlayGlyph();
            if (IsLoaded)
            {
                player.Play();
                Log.Write("LoadAudio play: " + item.Path);
                StartOpenWatchdog();
            }
        }
        void SetupImageGrid()
        {
            if (gridItems != null || items.Count != 1) return;
            try
            {
                string current = items[0].Path;
                string folder = System.IO.Path.GetDirectoryName(current);
                IntPtr folderWindow = explorerWindow != IntPtr.Zero ? explorerWindow : Native.GetForegroundWindow();
                List<ShellContext.GridItem> grid = ShellContext.GetFolderImages(folder, folderWindow);
                if (grid.Count < 2) return;
                int cur = -1;
                for (int i = 0; i < grid.Count; i++)
                {
                    if (string.Equals(grid[i].Path, current, StringComparison.OrdinalIgnoreCase)) { cur = i; break; }
                }
                if (cur < 0) return;
                gridItems = grid;
                items.Clear();
                foreach (ShellContext.GridItem g in grid) items.Add(new VideoItem(g.Path));
                index = cur;
            }
            catch (Exception ex)
            {
                Log.Write("SetupImageGrid failed: " + ex.Message);
            }
        }

        public bool IsImageMode
        {
            get { return isImage; }
        }

        public bool IsWordMode
        {
            get
            {
                try
                {
                    if (index < 0 || index >= items.Count) return false;
                    string ext = System.IO.Path.GetExtension(items[index].Path).ToLowerInvariant();
                    return ext == ".docx" || ext == ".doc";
                }
                catch { return false; }
            }
        }

        public IntPtr ExplorerWindow
        {
            get { return explorerWindow; }
        }

        /// <summary>Paths currently shown in the preview (one when navigating an image grid).</summary>
        public List<string> PreviewedPaths
        {
            get
            {
                List<string> list = new List<string>();
                if (gridItems != null && index >= 0 && index < gridItems.Count)
                {
                    list.Add(gridItems[index].Path);
                    return list;
                }
                foreach (VideoItem it in items) list.Add(it.Path);
                return list;
            }
        }

        /// <summary>Switch this preview to another Explorer selection without closing it.</summary>
        public void Retarget(List<VideoItem> newItems)
        {
            if (newItems == null || newItems.Count == 0) return;
            items.Clear();
            foreach (VideoItem it in newItems) items.Add(it);
            index = 0;
            gridItems = null;
            LoadItem(0);
        }

        public void NavigateArrow(int dx, int dy)
        {
            if (rotationInProgress) return;
            int step = (dx > 0 || dy > 0) ? 1 : -1;
            if (isImage)
            {
                if (gridItems != null) NavigateGrid(dx, dy);
                else if (items.Count > 1) Step(step);
                return;
            }
            if (IsWordMode)
            {
                if (items.Count > 1)
                {
                    Step(step);
                    if (gridItems != null)
                    {
                        try { ShellContext.SelectInExplorer(explorerWindow, items[index].Path); } catch { }
                    }
                }
            }
        }

        void NavigateGrid(int dx, int dy)
        {
            if (gridItems == null || !isImage) return;
            if (index < 0 || index >= gridItems.Count) return;
            ShellContext.GridItem cur = gridItems[index];
            ShellContext.GridItem target = null;
            foreach (ShellContext.GridItem g in gridItems)
            {
                if (dx != 0 && g.Row == cur.Row && g.Col == cur.Col + dx) { target = g; break; }
                if (dy != 0 && g.Col == cur.Col && g.Row == cur.Row + dy) { target = g; break; }
            }
            if (target == null) return;
            int idx = gridItems.IndexOf(target);
            if (idx >= 0)
            {
                LoadItem(idx);
                try { ShellContext.SelectInExplorer(explorerWindow, gridItems[idx].Path); } catch { }
            }
        }

        static bool IsDocPagePath(string path)
        {
            string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            return ext == ".docx" || ext == ".pdf";
        }

        void GetDocumentWindowSize(out double w, out double h)
        {
            Rect wa = SystemParameters.WorkArea;
            w = Math.Min(wa.Width * 0.86, 780);
            h = Math.Min(wa.Height * 0.88, 1000);
            if (w < 320) w = 320;
            if (h < 240) h = 240;
        }

        void ApplyTargetSize(double w, double h)
        {
            if (w <= 0 || h <= 0) return;
            try
            {
                targetW = w;
                targetH = h;
                Width = w;
                Height = h;
                Left = SystemParameters.WorkArea.Left + (SystemParameters.WorkArea.Width - w) / 2;
                Top = SystemParameters.WorkArea.Top + (SystemParameters.WorkArea.Height - h) / 2;
                if (rootElement != null)
                {
                    rootElement.Width = w;
                    rootElement.Height = h;
                }
                if (contentScale != null)
                {
                    contentScale.ScaleX = 1;
                    contentScale.ScaleY = 1;
                }
            }
            catch (Exception ex)
            {
                Log.Write("ApplyTargetSize failed: " + ex.Message);
            }
        }

        void FitOfficeContent()
        {
            try
            {
                if (officeScroll == null) return;
                if (officeScroll.Content is OfficePageViewer) return;
                if (officeScroll.Content is OfficeFlowViewer) return;
                if (officeScroll.Content is OfficeXpsViewer) return;
                FrameworkElement fe = officeScroll.Content as FrameworkElement;
                if (fe == null) return;
                double natural = fe.Width;
                if (double.IsNaN(natural) || natural <= 0) return;
                double avail = officeScroll.ActualWidth;
                if (avail <= 4) avail = Width - 2;
                if (officeScroll.ComputedVerticalScrollBarVisibility == Visibility.Visible)
                {
                    avail -= SystemParameters.VerticalScrollBarWidth;
                }
                avail -= 2;
                double s = avail / natural;
                if (s > 3.0) s = 3.0;
                if (s <= 0.05) return;
                if (Math.Abs(s - officeScale) < 0.004) return;
                officeScale = s;
                fe.LayoutTransform = new ScaleTransform(s, s);
            }
            catch
            {
            }
        }

        void SetOfficeChrome(bool office)
        {
            if (header == null || footer == null) return;
            if (office)
            {
                SolidColorBrush frost = new SolidColorBrush(Theme.IsDark ? Color.FromRgb(0x2C, 0x2C, 0x2E) : Color.FromRgb(0xF2, 0xF2, 0xF7));
                header.Background = frost;
                footer.Background = frost;
            }
            else
            {
                Color c = Theme.IsDark ? Color.FromArgb(0x26, 0x00, 0x00, 0x00) : Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF);
                header.Background = new SolidColorBrush(c);
                footer.Background = new SolidColorBrush(c);
            }
        }

        bool BackdropIsDark()
        {
            try
            {
                BitmapSource src = glassBg != null ? glassBg.Source as BitmapSource : null;
                if (src == null || src.PixelWidth <= 0) return Theme.IsDark;
                FormatConvertedBitmap conv = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                double sx = 24.0 / conv.PixelWidth;
                double sy = 24.0 / conv.PixelHeight;
                TransformedBitmap small = new TransformedBitmap(conv, new ScaleTransform(sx, sy));
                int w = small.PixelWidth, h = small.PixelHeight;
                byte[] px = new byte[w * h * 4];
                small.CopyPixels(px, w * 4, 0);
                double sum = 0;
                for (int i = 0; i + 3 < px.Length; i += 4)
                {
                    double l = (0.299 * px[i + 2] + 0.587 * px[i + 1] + 0.114 * px[i]) / 255.0;
                    sum += l;
                }
                return sum / (w * h) < 0.5;
            }
            catch
            {
                return Theme.IsDark;
            }
        }

        void LoadOffice(VideoItem item)
        {
            if (textViewer != null) textViewer.Visibility = Visibility.Collapsed;
            ApplyAudioBackdrop(false);
        footerRow.Height = new GridLength(0);
        if (footer != null) footer.Visibility = Visibility.Collapsed;
            videoBox.Visibility = Visibility.Collapsed;
            videoBox.Opacity = 1;
            imageBox.Visibility = Visibility.Collapsed;
            videoControls.Visibility = Visibility.Collapsed;
            imageInfo.Visibility = Visibility.Collapsed;
            trimBtn.Visibility = Visibility.Collapsed;
            playBtn.Visibility = Visibility.Collapsed;
            muteBtn.Visibility = Visibility.Collapsed;
            if (audioBox != null) audioBox.Visibility = Visibility.Collapsed;
            seekStep = 10;
            UpdateSeekButtons(10);
            if (rotateBtn != null) rotateBtn.Visibility = Visibility.Visible;
            if (fullscreenBtn != null) fullscreenBtn.Visibility = Visibility.Visible;
            officeScroll.Visibility = Visibility.Visible;
            officeScroll.Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
            SetOfficeChrome(true);
            string cachedXps;
            if (WordXps.IsAvailable() && OfficePreview.NeedsWordLayout(item.Path) && !WordXps.TryGetCached(item.Path, out cachedXps))
            {
                loadingText.Visibility = Visibility.Visible;
                Panel.SetZIndex(loadingText, 100);
                officeScroll.Visibility = Visibility.Collapsed;
                officeScroll.Content = null;
                officeViewer = null;
                if (convertPanel != null) convertPanel.Visibility = Visibility.Collapsed;
                int gen = ++officeGeneration;
                string src = item.Path;
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    WordXps.GetOrConvert(src);
                    if (gen != officeGeneration) return;
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (gen != officeGeneration || !IsVisible) return;
                        try { FinishLoadOffice(item); }
                        catch (Exception ex) { Log.Write("office load failed: " + ex.Message); }
                    }));
                });
                return;
            }
            FinishLoadOffice(item);
            return;
        }

        void FinishLoadOffice(VideoItem item)
        {
            loadingText.Visibility = Visibility.Collapsed;
            if (convertPanel != null) convertPanel.Visibility = Visibility.Collapsed;
            officeScroll.Visibility = Visibility.Visible;
            string officeExt = System.IO.Path.GetExtension(item.Path).ToLowerInvariant();
            bool legacyOffice = (officeExt == ".doc" || officeExt == ".xls" || officeExt == ".ppt");
            try
            {
                if (LegacyPreview.Current != null && !legacyOffice)
                {
                    try { LegacyPreview.Current.UnloadPreview(); } catch { }
                    LegacyPreview.Current = null;
                }
                // Office documents render on a white page (Word/Excel/PowerPoint layout),
                // always with dark ink for readability.
                int tOffice = Environment.TickCount;
                officeScroll.Content = OfficePreview.Build(item.Path, false);
                Log.Write("office build: " + item.Name + " " + (Environment.TickCount - tOffice) + "ms");
            }
            catch (Exception ex)
            {
                Log.Write("office load failed: " + ex.Message);
                officeScroll.Content = null;
            }

            officeViewer = officeScroll.Content as OfficePageViewer;
            OfficeFlowViewer flowViewer = officeScroll.Content as OfficeFlowViewer;
            OfficeXpsViewer xpsViewer = officeScroll.Content as OfficeXpsViewer;
            if (officeViewer != null)
            {
                officeScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
                officeScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            }
            else if (flowViewer != null)
            {
                officeScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
                officeScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            }
            else if (xpsViewer != null)
            {
                officeScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
                officeScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            }
            else if (officeScroll.Content is LegacyPreviewHost)
            {
                officeScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
                officeScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            }
            else
            {
                // Use the overlay auto-hiding scrollbars instead of the classic always-visible bars.
                officeScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
                officeScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
                officeScale = 1;
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(FitOfficeContent));
            }
            if (officeViewer != null)
            {
                Rect wa3 = SystemParameters.WorkArea;
                double winH = Math.Min(wa3.Height * 0.92, 1200);
                double aspect = officeViewer.PageWidthValue / officeViewer.PageHeightValue;
                double winW = Math.Min(wa3.Width * 0.86, (winH - 58) * aspect);
                ApplyTargetSize(Math.Max(320, winW), Math.Max(240, winH));
            }
            else if (flowViewer != null)
            {
                Rect wa5 = SystemParameters.WorkArea;
                double winH = Math.Min(wa5.Height * 0.92, 1200);
                double aspect = flowViewer.PageWidthValue / Math.Max(1, flowViewer.PageHeightValue);
                double winW = Math.Min(wa5.Width * 0.86, (winH - 58) * aspect);
                ApplyTargetSize(Math.Max(320, winW), Math.Max(240, winH));
            }
            else if (xpsViewer != null)
            {
                Rect wa6 = SystemParameters.WorkArea;
                double winH = Math.Min(wa6.Height * 0.92, 1200);
                double aspect = xpsViewer.PageWidthValue / Math.Max(1, xpsViewer.PageHeightValue);
                double winW = Math.Min(wa6.Width * 0.86, (winH - 58) * aspect);
                ApplyTargetSize(Math.Max(320, winW), Math.Max(240, winH));
            }
            else if (officeScroll.Content is LegacyPreviewHost)
            {
                Rect wa4 = SystemParameters.WorkArea;
                string lx = System.IO.Path.GetExtension(item.Path).ToLowerInvariant();
                double w, h;
                if (lx == ".ppt")
                {
                    w = Math.Min(wa4.Width * 0.86, 1100);
                    h = Math.Min(wa4.Height * 0.92, w * 9.0 / 16.0 + 58);
                }
                else if (lx == ".xls")
                {
                    w = Math.Min(wa4.Width * 0.86, 1000);
                    h = Math.Min(wa4.Height * 0.92, w * 0.62 + 58);
                }
                else
                {
                    // Word's preview handler renders the page at 100%; give it the full page
                    // width plus its scrollbar so no horizontal scrollbar is needed.
                    h = Math.Min(wa4.Height * 0.92, 1200);
                    w = Math.Min(wa4.Width * 0.86, 794.0 + 24);
                }
                ApplyTargetSize(Math.Max(320, w), Math.Max(240, h));
            }
            else
            {
                AdjustWindowSize(860, 368);
            }
            imageInfo.Text = "";
        }

        void LoadText(VideoItem item)
        {
            ApplyAudioBackdrop(false);
            footerRow.Height = new GridLength(0);
            if (footer != null) footer.Visibility = Visibility.Collapsed;
            officeViewer = null;
            officeScroll.Visibility = Visibility.Collapsed;
            officeScroll.Background = Brushes.Transparent;
            SetOfficeChrome(true);
            videoBox.Visibility = Visibility.Collapsed;
            videoBox.Opacity = 1;
            imageBox.Visibility = Visibility.Collapsed;
            videoControls.Visibility = Visibility.Collapsed;
            imageInfo.Visibility = Visibility.Collapsed;
            trimBtn.Visibility = Visibility.Collapsed;
            playBtn.Visibility = Visibility.Collapsed;
            muteBtn.Visibility = Visibility.Collapsed;
            if (audioBox != null) audioBox.Visibility = Visibility.Collapsed;
            if (rotateBtn != null) rotateBtn.Visibility = Visibility.Collapsed;
            if (fullscreenBtn != null) fullscreenBtn.Visibility = Visibility.Collapsed;
            seekStep = 10;
            UpdateSeekButtons(10);
            errorPanel.Visibility = Visibility.Collapsed;
            loadingText.Visibility = Visibility.Visible;
            try
            {
                bool truncated;
                string text = ReadTextFile(item.Path, out truncated);
                if (string.IsNullOrEmpty(text)) text = "\uFF08\u7A7A\u6587\u4EF6\uFF09";
                textViewer.Text = text;
                textViewer.ScrollToHome();
                textViewer.Visibility = Visibility.Visible;
                loadingText.Visibility = Visibility.Collapsed;
                Log.Write("LoadText: " + item.Path + " chars=" + text.Length + (truncated ? " truncated" : ""));
            }
            catch (Exception ex)
            {
                Log.Write("text load failed: " + ex.Message);
                textViewer.Visibility = Visibility.Collapsed;
                loadingText.Visibility = Visibility.Collapsed;
                errorPanel.Visibility = Visibility.Visible;
                errorDetail.Text = item.Name + "\n\n" + ex.Message;
            }
        }

        static string ReadTextFile(string path, out bool truncated)
        {
            truncated = false;
            const int cap = 4 * 1024 * 1024;
            byte[] data;
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                int len = (int)Math.Min(fs.Length, cap);
                data = new byte[len];
                int read = 0;
                while (read < len)
                {
                    int n = fs.Read(data, read, len - read);
                    if (n <= 0) break;
                    read += n;
                }
                if (read != len) Array.Resize(ref data, read);
                truncated = fs.Length > read;
            }
            if (data.Length == 0) return "";
            string text;
            if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF)
                text = Encoding.UTF8.GetString(data, 3, data.Length - 3);
            else if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE)
                text = Encoding.Unicode.GetString(data, 2, data.Length - 2);
            else if (data.Length >= 2 && data[0] == 0xFE && data[1] == 0xFF)
                text = Encoding.BigEndianUnicode.GetString(data, 2, data.Length - 2);
            else
            {
                try { text = new UTF8Encoding(false, true).GetString(data); }
                catch { text = Encoding.Default.GetString(data); }
            }
            if (truncated) text += "\r\n\r\n\u2014\u2014 \u6587\u4EF6\u8F83\u5927\uFF0C\u4EC5\u663E\u793A\u524D 4 MB \u2014\u2014";
            return text;
        }
        void LoadImage(VideoItem item)
        {
            if (textViewer != null) textViewer.Visibility = Visibility.Collapsed;
            ApplyAudioBackdrop(false);
        footerRow.Height = new GridLength(0);
        if (footer != null) footer.Visibility = Visibility.Collapsed;
            officeViewer = null;
            officeScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            officeScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            officeScroll.Visibility = Visibility.Collapsed;
            officeScroll.Background = Brushes.Transparent;
            SetOfficeChrome(false);
            loadingText.Visibility = Visibility.Collapsed;
            videoBox.Visibility = Visibility.Collapsed;
            videoBox.Opacity = 1;
            imageBox.Visibility = Visibility.Visible;
            videoControls.Visibility = Visibility.Collapsed;
            imageInfo.Visibility = Visibility.Collapsed;
            trimBtn.Visibility = Visibility.Collapsed;
            playBtn.Visibility = Visibility.Collapsed;
            muteBtn.Visibility = Visibility.Collapsed;

            if (audioBox != null) audioBox.Visibility = Visibility.Collapsed;
            seekStep = 10;
            UpdateSeekButtons(10);
            if (rotateBtn != null) rotateBtn.Visibility = Visibility.Visible;
            if (fullscreenBtn != null) fullscreenBtn.Visibility = Visibility.Visible;
            pic.Source = null;
            string imagePath = item.Path;
            string imageName = item.Name;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                int loadStart = Environment.TickCount;
                BitmapImage bmp = null;
                string error = null;
                try
                {
                    bmp = LoadBitmapImageFromFile(imagePath, 2560, false);
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                }

                // RAW / unsupported formats: let ffmpeg decode a frame, then load that PNG.
                if (bmp == null)
                {
                    string tempPng = null;
                    try
                    {
                        string ffmpeg = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "ffmpeg.exe");
                        if (System.IO.File.Exists(ffmpeg))
                        {
                            tempPng = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ql_raw_" + Guid.NewGuid().ToString("N") + ".png");
                            string args = string.Format("-y -hide_banner -loglevel error -i \"{0}\" -frames:v 1 -vf \"scale=2560:-1\" \"{1}\"", imagePath, tempPng);
                            RunProcess(ffmpeg, args);
                            if (System.IO.File.Exists(tempPng))
                            {
                                bmp = new BitmapImage();
                                bmp.BeginInit();
                                bmp.UriSource = new Uri(tempPng);
                                bmp.CacheOption = BitmapCacheOption.OnLoad;
                                bmp.EndInit();
                                bmp.Freeze();
                                error = null;
                            }
                        }
                    }
                    catch
                    {
                    }
                    finally
                    {
                        try { if (tempPng != null && System.IO.File.Exists(tempPng)) System.IO.File.Delete(tempPng); } catch { }
                    }
                }
                int elapsed = Environment.TickCount - loadStart;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!isImage) return;
                    if (bmp == null)
                    {
                        Log.Write("image load failed: " + error);
                        imageBox.Visibility = Visibility.Collapsed;
                        errorPanel.Visibility = Visibility.Visible;
                        errorDetail.Text = imageName + "\n\n这个图片格式无法解码（WPF 不支持 webp 等格式时会出现）。";
                        imageInfo.Text = "";
                        return;
                    }
                    Log.Write("t-image " + elapsed);
                    pic.Source = bmp;
                    pic.Width = bmp.PixelWidth;
                    pic.Height = bmp.PixelHeight;
                    AdjustWindowSize(bmp.PixelWidth, bmp.PixelHeight);
                    long size = 0;
                    try { size = new FileInfo(imagePath).Length; } catch { }
                    imageInfo.Text = bmp.PixelWidth + " × " + bmp.PixelHeight + "   ·   " + AppInfo.FormatSize(size);
                }));
            });
        }

        void AdjustWindowSize(double contentW, double contentH)
        {
            if (contentW <= 0 || contentH <= 0) return;
            try
            {
                double[] t = ComputeSize(SystemParameters.WorkArea, contentW, contentH, isImage);
                if (Math.Abs(t[0] - targetW) < 4 && Math.Abs(t[1] - targetH) < 4) return;
                targetW = t[0];
                targetH = t[1];
                Width = targetW;
                Height = targetH;
                Left = SystemParameters.WorkArea.Left + (SystemParameters.WorkArea.Width - targetW) / 2;
                Top = SystemParameters.WorkArea.Top + (SystemParameters.WorkArea.Height - targetH) / 2;
                if (rootElement != null)
                {
                    rootElement.Width = targetW;
                    rootElement.Height = targetH;
                }
                if (contentScale != null)
                {
                    contentScale.ScaleX = 1;
                    contentScale.ScaleY = 1;
                }
            }
            catch (Exception ex)
            {
                Log.Write("AdjustWindowSize failed: " + ex.Message);
            }
        }

        void UpdateChrome()
        {
            defaultAppName = AppInfo.GetDefaultAppName(items[index].Path);
            if (openBtnText != null) openBtnText.Text = "用 " + defaultAppName + " 打开";
            openBtn.ToolTip = "用默认应用（" + defaultAppName + "）打开";
        }

        void UpdateHeader()
        {
            if (items.Count == 0) return;
            VideoItem item = items[index];
            titleText.Text = item.Name;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(UpdateTitleTooltip));
            string meta;
            if (items.Count > 1) meta = string.Format("{0} / {1}", index + 1, items.Count);
            else meta = "\u7A7A\u683C\u5173\u95ED";
            if (usingMpv && mpvPlayer != null)
            {
                int vw, vh;
                mpvPlayer.GetVideoSize(out vw, out vh);
                TimeSpan durM = TimeSpan.FromSeconds(mpvPlayer.GetDuration());
                if (vw > 0 && vh > 0) meta += "   ·   " + vw + " × " + vh;
                if (durM > TimeSpan.Zero) meta += "   ·   " + FormatDuration(durM);
                subText.Text = meta;
                return;
            }
            if (isAudio)
            {
                TimeSpan durA = TimeSpan.Zero;
                try { if (player.NaturalDuration.HasTimeSpan) durA = player.NaturalDuration.TimeSpan; } catch { }
                string ma = "\u97F3\u9891";
                if (durA > TimeSpan.Zero) ma += "   \u00B7   " + FormatDuration(durA);
                subText.Text = ma;
                return;
            }
            if (isText)
            {
                subText.Text = meta + "   \u00B7   \u6587\u672C";
                return;
            }
            if (!isImage && !isOffice)
            {
                TimeSpan dur = TimeSpan.Zero;
                try { if (player.NaturalDuration.HasTimeSpan) dur = player.NaturalDuration.TimeSpan; } catch { }
                string res = player.NaturalVideoWidth > 0
                    ? player.NaturalVideoWidth + " \u00D7 " + player.NaturalVideoHeight
                    : "";
                if (!string.IsNullOrEmpty(res)) meta += "   \u00B7   " + res;
                if (dur > TimeSpan.Zero) meta += "   \u00B7   " + FormatDuration(dur);
            }
            subText.Text = meta;
        }
        void OnMediaOpened(object sender, RoutedEventArgs e)
        {
            mediaOpened = true;
            loadingText.Visibility = Visibility.Collapsed;
            if (openWatchdog != null) openWatchdog.Stop();
            Log.Write("MediaOpened: " + (items.Count > index ? items[index].Name : "?") + " " + player.NaturalVideoWidth + "x" + player.NaturalVideoHeight);
            errorPanel.Visibility = Visibility.Collapsed;
            ApplyVideoOrientation(player.NaturalVideoWidth, player.NaturalVideoHeight);
            if (isAudio)
            {
                if (audioBox != null) audioBox.Visibility = Visibility.Visible;
            }
            else
            {
                videoBox.Visibility = Visibility.Visible;
                int w = player.NaturalVideoWidth;
                int h = player.NaturalVideoHeight;
                if (w > 0 && h > 0)
                {
                    player.Width = w;
                    player.Height = h;
                    double a = ((angle % 360) + 360) % 360;
                    if (a == 90 || a == 270) { int t = w; w = h; h = t; }
                    AdjustWindowSize(w, h);
                }
            }
            UpdateHeader();
            UpdateProgress();
            if (isPlaying)
            {
                player.Play();
            }
        }
        void OnMediaFailed(object sender, ExceptionRoutedEventArgs e)
        {
            if (rotationInProgress) { loadingText.Visibility = Visibility.Collapsed; return; }
            if (openWatchdog != null) openWatchdog.Stop();
            loadingText.Visibility = Visibility.Collapsed;
            Log.Write("MediaFailed for " + (items.Count > index ? items[index].Path : "?") + " : " + (e.ErrorException == null ? "?" : e.ErrorException.Message));
            videoBox.Visibility = Visibility.Collapsed;
            if (isAudio && audioBox != null) audioBox.Visibility = Visibility.Collapsed;
            string name = items.Count > index ? items[index].Name : "";
            if (!isAudio && TryMpvFallback())
            {
                return;
            }
            if (!isAudio && TryConvertFallback())
            {
                return;
            }
            errorPanel.Visibility = Visibility.Visible;
            if (isAudio)
            {
                errorDetail.Text = name + "\n\n\u65E0\u6CD5\u64AD\u653E\u8FD9\u4E2A\u97F3\u9891\u3002\u7CFB\u7EDF\u53EF\u80FD\u7F3A\u5C11\u5BF9\u5E94\u89E3\u7801\u5668\uFF08\u5982 FLAC / OGG \u53EF\u80FD\u9700\u8981\u5B89\u88C5\u6269\u5C55\uFF09\uFF0C\u6216\u6587\u4EF6\u5DF2\u635F\u574F\u3002";
            }
            else if (convertFailed)
            {
                errorDetail.Text = name + "\n\n\u89C6\u9891\u7F16\u7801\u4E0D\u53D7\u652F\u6301\uFF08\u5982 AV1\uFF09\uFF0C\u81EA\u52A8\u8F6C\u7801\u9884\u89C8\u4E5F\u5931\u8D25\u4E86\u3002\u8BF7\u7528\u9ED8\u8BA4\u5E94\u7528\u6253\u5F00\u3002";
            }
            else if (triedConverted)
            {
                errorDetail.Text = name + "\n\n\u8F6C\u7801\u540E\u7684\u9884\u89C8\u4ECD\u65E0\u6CD5\u64AD\u653E\uFF0C\u8BF7\u7528\u9ED8\u8BA4\u5E94\u7528\u6253\u5F00\u3002";
            }
            else
            {
                errorDetail.Text = name + "\n\n\u7CFB\u7EDF\u7F3A\u5C11\u80FD\u89E3\u7801\u8FD9\u4E2A\u89C6\u9891\u7684\u7EC4\u4EF6\uFF08\u5982 HEVC / AV1\uFF09\u3002\u53EF\u5C1D\u8BD5\u5B89\u88C5\u5BF9\u5E94\u7684\u89C6\u9891\u6269\u5C55\uFF1B\u5982\u679C\u672C\u673A\u5DF2\u80FD\u7528\u5176\u4ED6\u64AD\u653E\u5668\u6253\u5F00\uFF0C\u8BF7\u7528\u53F3\u4E0A\u89D2\u300C\u7528\u9ED8\u8BA4\u5E94\u7528\u6253\u5F00\u300D\u3002";
            }
            isPlaying = false;
            UpdatePlayGlyph();
            UpdateHeader();
        }

        void OnMediaEnded(object sender, RoutedEventArgs e)
        {
            Log.Write("MediaEnded at pos=" + player.Position + " durationKnown=" + player.NaturalDuration.HasTimeSpan);
            bool noDuration = !(player.NaturalDuration.HasTimeSpan && player.NaturalDuration.TimeSpan.TotalSeconds > 0.5);
            isPlaying = false;
            UpdatePlayGlyph();
            UpdateProgress();
            if (noDuration)
            {
                subText.Text = "时长不可读（片段可能不完整，只能显示首帧）";
            }
        }

        void StartOpenWatchdog()
        {
            if (openWatchdog == null)
            {
                openWatchdog = new DispatcherTimer(DispatcherPriority.Background);
                openWatchdog.Interval = TimeSpan.FromMilliseconds(3000);
                openWatchdog.Tick += OnOpenWatchdog;
            }
            openWatchdog.Stop();
            openWatchdog.Start();
        }

        void OnOpenWatchdog(object sender, EventArgs e)
        {
            openWatchdog.Stop();
            if (mediaOpened || closing || isImage) return;
            if (openRetries >= 5)
            {
                Log.Write("media never opened, giving up");
                return;
            }
            openRetries++;
            Log.Write("media open timeout, retry " + openRetries);
            try { player.Stop(); } catch { }
            try { player.Close(); } catch { }
            player.Source = new Uri(items[index].Path);
            player.Position = TimeSpan.Zero;
            player.Play();
            StartOpenWatchdog();
        }

        void TogglePlay()
        {
            if (isImage) return;
            if (usingMpv && mpvPlayer != null)
            {
                if (isPlaying)
                {
                    mpvPlayer.Pause();
                    isPlaying = false;
                }
                else
                {
                    if (mpvPlayer.IsEof()) mpvPlayer.SeekAbsolute(0);
                    mpvPlayer.Play();
                    isPlaying = true;
                }
                UpdatePlayGlyph();
                return;
            }
            if (player.Source == null) return;
            if (isPlaying)
            {
                player.Pause();
                isPlaying = false;
            }
            else
            {
                bool ended = player.NaturalDuration.HasTimeSpan && player.Position >= player.NaturalDuration.TimeSpan;
                if (ended) player.Position = TimeSpan.Zero;
                player.Play();
                isPlaying = true;
            }
            UpdatePlayGlyph();
        }

        void ToggleMute()
        {
            muted = !muted;
            if (mpvPlayer != null) mpvPlayer.SetMuted(muted);
            else player.IsMuted = muted;
            UpdateMuteGlyph();
        }

        void PanImageByWheel(double screenDx, double screenDy)
        {
            if (imagePanTransform == null || stage == null || pic == null) return;
            double s, maxSX, maxSY, maxPX, maxPY;
            GetImageGeometry(out s, out maxSX, out maxSY, out maxPX, out maxPY);
            if (maxSX <= 0.5 && maxSY <= 0.5) return;
            double sx, sy;
            ImagePanToScreen(out sx, out sy);
            double targetX = Math.Max(-maxSX, Math.Min(maxSX, sx + screenDx));
            double targetY = Math.Max(-maxSY, Math.Min(maxSY, sy + screenDy));
            double px, py;
            ImageScreenToPan(targetX, targetY, out px, out py);
            imagePanTransform.X = px;
            imagePanTransform.Y = py;
            ClampImagePan();
            UpdateImageScrollIndicators();
        }

        void ApplyImageZoom(double factor)
        {
            if (imageZoomTransform == null || factor <= 0) return;
            double prev = imageZoom;
            // 100% (the size the image had when it opened) is the minimum zoom.
            imageZoom = Math.Max(1.0, Math.Min(6.0, imageZoom * factor));
            if (imageZoom <= 1.0001 && prev > 1.0001 && imagePanTransform != null)
            {
                imagePanTransform.X = 0;
                imagePanTransform.Y = 0;
            }
            imageZoomTransform.ScaleX = imageZoom;
            imageZoomTransform.ScaleY = imageZoom;
            if (zoomResetBtn != null)
            {
                zoomResetBtn.Visibility = imageZoom > 1.01 ? Visibility.Visible : Visibility.Collapsed;
            }
            ClampImagePan();
            UpdateImageScrollIndicators();
        }
        void UpdateImageScrollIndicators()
        {
            if (imageScrollBars == null || stage == null || pic == null) return;
            double sw = stage.ActualWidth, sh = stage.ActualHeight;
            if (sw <= 1 || sh <= 1) return;
            double s, maxSX, maxSY, maxPX, maxPY;
            GetImageGeometry(out s, out maxSX, out maxSY, out maxPX, out maxPY);
            double sx, sy;
            ImagePanToScreen(out sx, out sy);
            bool needH = maxSX > 1, needV = maxSY > 1;
            double hr = maxSX > 0 ? (maxSX - sx) / (2 * maxSX) : 0;
            double vr = maxSY > 0 ? (maxSY - sy) / (2 * maxSY) : 0;
            double hView = maxSX > 0 ? sw / (sw + 2 * maxSX) : 1;
            double vView = maxSY > 0 ? sh / (sh + 2 * maxSY) : 1;
            imageScrollBars.FlashManual(needV, vr, vView, needH, hr, hView);
        }
        // Fit scale of the picture inside the stage plus the on-screen pan range. All limits are
        // computed from the picture's displayed size so panning/zooming can never reveal the
        // background around the image.
        void GetImageGeometry(out double scale, out double maxScreenX, out double maxScreenY, out double maxPanX, out double maxPanY)
        {
            scale = 1; maxScreenX = maxScreenY = maxPanX = maxPanY = 0;
            if (stage == null || pic == null) return;
            double sw = stage.ActualWidth, sh = stage.ActualHeight;
            if (sw <= 1 || sh <= 1) return;
            double ow = 0, oh = 0;
            BitmapSource bs = pic.Source as BitmapSource;
            if (bs != null) { ow = bs.PixelWidth; oh = bs.PixelHeight; }
            if (ow <= 0) ow = pic.ActualWidth;
            if (oh <= 0) oh = pic.ActualHeight;
            if (ow <= 0 || oh <= 0) return;
            double a = ((angle % 360) + 360) % 360;
            bool swapped = Math.Abs(a - 90) < 0.5 || Math.Abs(a - 270) < 0.5;
            double iw = swapped ? oh : ow;
            double ih = swapped ? ow : oh;
            scale = Math.Min(sw / iw, sh / ih);
            if (scale <= 0) { scale = 1; }
            double screenW = iw * scale;
            double screenH = ih * scale;
            maxScreenX = Math.Max(0, (screenW * imageZoom - sw) / 2);
            maxScreenY = Math.Max(0, (screenH * imageZoom - sh) / 2);
            if (swapped) { maxPanX = maxScreenY / scale; maxPanY = maxScreenX / scale; }
            else { maxPanX = maxScreenX / scale; maxPanY = maxScreenY / scale; }
        }
        void ImagePanToScreen(out double sx, out double sy)
        {
            sx = sy = 0;
            if (imagePanTransform == null || stage == null || pic == null) return;
            double s, msx, msy, mpx, mpy;
            GetImageGeometry(out s, out msx, out msy, out mpx, out mpy);
            double a = ((angle % 360) + 360) % 360 * Math.PI / 180.0;
            double cos = Math.Cos(a), sin = Math.Sin(a);
            double px = imagePanTransform.X, py = imagePanTransform.Y;
            sx = (px * cos - py * sin) * s;
            sy = (px * sin + py * cos) * s;
        }
        void ImageScreenToPan(double sx, double sy, out double px, out double py)
        {
            px = py = 0;
            if (imagePanTransform == null || stage == null || pic == null) return;
            double s, msx, msy, mpx, mpy;
            GetImageGeometry(out s, out msx, out msy, out mpx, out mpy);
            if (s <= 0) s = 1;
            double a = ((angle % 360) + 360) % 360 * Math.PI / 180.0;
            double cos = Math.Cos(a), sin = Math.Sin(a);
            double x = sx / s, y = sy / s;
            px = x * cos + y * sin;
            py = -x * sin + y * cos;
        }
        void ClampImagePan()
        {
            if (imagePanTransform == null || stage == null || pic == null) return;
            double s, msx, msy, maxPX, maxPY;
            GetImageGeometry(out s, out msx, out msy, out maxPX, out maxPY);
            if (imagePanTransform.X > maxPX) imagePanTransform.X = maxPX;
            if (imagePanTransform.X < -maxPX) imagePanTransform.X = -maxPX;
            if (imagePanTransform.Y > maxPY) imagePanTransform.Y = maxPY;
            if (imagePanTransform.Y < -maxPY) imagePanTransform.Y = -maxPY;
        }
        void UpdatePlayGlyph()
        {
            if (playGlyph == null) return;
            playGlyph.Data = Geometry.Parse(isPlaying
                ? "M 8,5 L 11.2,5 L 11.2,21 L 8,21 Z M 14.8,5 L 18,5 L 18,21 L 14.8,21 Z"
                : "M 8.2,4.6 L 20.2,13 L 8.2,21.4 Z");
        }

        void UpdateMuteGlyph()
        {
            bool zeroVol = mpvPlayer != null ? (volumeSlider != null && volumeSlider.Value <= 0.001) : (player.Volume <= 0.001);
            muteBtn.Content = (muted || zeroVol) ? "\uE74F" : "\uE767";
        }

        void Rotate(double delta)
        {
            if (rotationInProgress || imageRotateSaving) return;
            SetRotation(angle + delta);
            if (IsVideoPreview()) ScheduleRotationPrompt();
            else if (isImage) ScheduleImageRotationSave();
        }

        bool IsVideoPreview()
        {
            return !isImage && !isAudio && !isOffice && !isText;
        }

        void ScheduleRotationPrompt()
        {
            if (closing || rotationInProgress || !IsVideoPreview()) return;
            double a = ((angle % 360) + 360) % 360;
            if (a < 0.01)
            {
                if (rotationPromptTimer != null) rotationPromptTimer.Stop();
                return;
            }
            if (rotationPromptTimer == null)
            {
                rotationPromptTimer = new DispatcherTimer(DispatcherPriority.Normal);
                rotationPromptTimer.Interval = TimeSpan.FromMilliseconds(700);
                rotationPromptTimer.Tick += delegate
                {
                    rotationPromptTimer.Stop();
                    PromptRotation();
                };
            }
            rotationPromptTimer.Stop();
            rotationPromptTimer.Start();
        }

        void PromptRotation()
        {
            if (closing || rotationInProgress || converting || !IsVideoPreview()) return;
            double a = ((angle % 360) + 360) % 360;
            if (a < 0.01 || items == null || index < 0 || index >= items.Count) return;
            string input = items[index].Path;
            if (string.IsNullOrEmpty(input) || !File.Exists(input)) return;
            Log.Write("rotation prompt: " + input + " angle=" + (int)a);
            bool confirmed = false;
            rotationPromptOpen = true;
            try
            {
                confirmed = QuickDialog.Confirm(this, "旋转视频",
                    "是否将视频按当前预览方向旋转 " + (int)a + "° 并写回原文件？\n\n原文件会被覆盖，处理期间请稍候。",
                    "旋转", "取消");
            }
            finally { rotationPromptOpen = false; }
            if (!confirmed) return;
            StartRotationSave(input, a);
        }

        bool IsRotationBusyOrPrompting()
        {
            return rotationInProgress || rotationPromptOpen || imageRotateSaving ||
                   (rotationPromptTimer != null && rotationPromptTimer.IsEnabled) ||
                   (imageRotateTimer != null && imageRotateTimer.IsEnabled);
        }

        void StopImageRotationTimer()
        {
            if (imageRotateTimer != null) imageRotateTimer.Stop();
        }

        void HandOffPendingImageRotation()
        {
            if (imageRotationHandedOff || !isImage || imageRotateSaving) return;
            if (items == null || index < 0 || index >= items.Count) return;
            if (imageRotateTimer == null || !imageRotateTimer.IsEnabled) return;
            string input = items[index].Path;
            double a = ((angle % 360) + 360) % 360;
            if (a < 0.01 || string.IsNullOrEmpty(input) || !File.Exists(input)) return;
            imageRotationHandedOff = true;
            StopImageRotationTimer();
            try { if (pic != null) pic.Source = null; } catch { }
            try { GC.Collect(); GC.WaitForPendingFinalizers(); } catch { }
            Log.Write("image rotation background start: " + input + " angle=" + (int)a);
            System.Threading.Thread t = new System.Threading.Thread(delegate()
            {
                try
                {
                    bool ok = RotateImageFile(input, a);
                    if (!ok) Log.Write("image rotation background failed: " + input);
                }
                catch (Exception ex)
                {
                    Log.Write("image rotation background failed: " + ex.Message);
                }
            });
            t.SetApartmentState(System.Threading.ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
        }

        void ScheduleImageRotationSave()
        {
            if (closing || !isImage || imageRotateSaving) return;
            double a = ((angle % 360) + 360) % 360;
            if (a < 0.01)
            {
                StopImageRotationTimer();
                return;
            }
            if (imageRotateTimer == null)
            {
                imageRotateTimer = new DispatcherTimer(DispatcherPriority.Normal);
                imageRotateTimer.Interval = TimeSpan.FromMilliseconds(700);
                imageRotateTimer.Tick += delegate
                {
                    imageRotateTimer.Stop();
                    SaveImageRotationNow();
                };
            }
            imageRotateTimer.Stop();
            imageRotateTimer.Start();
        }

        static bool IsWpfImageExtension(string ext)
        {
            return ext == ".jpg" || ext == ".jpeg" || ext == ".png" || ext == ".bmp" ||
                   ext == ".tif" || ext == ".tiff";
        }

        static BitmapSource RotateBitmapDeep(BitmapSource source, double degrees)
        {
            if (source == null) return null;
            BitmapSource rotated = source;
            if (degrees > 0.01)
            {
                TransformedBitmap tb = new TransformedBitmap(source, new RotateTransform(degrees));
                tb.Freeze();
                rotated = tb;
            }
            int w = rotated.PixelWidth, h = rotated.PixelHeight;
            int stride = (w * rotated.Format.BitsPerPixel + 7) / 8;
            byte[] pixels = new byte[stride * h];
            rotated.CopyPixels(pixels, stride, 0);
            BitmapSource copy = BitmapSource.Create(w, h, rotated.DpiX, rotated.DpiY, rotated.Format, rotated.Palette, pixels, stride);
            copy.Freeze();
            return copy;
        }

        bool RotateImageFile(string input, double a)
        {
            string ext = Path.GetExtension(input).ToLowerInvariant();
            if (IsWpfImageExtension(ext)) return RotateImageFileWpf(input, a, ext);
            if (ext == ".gif" || ext == ".webp") return RotateImageFileFfmpeg(input, a, ext);
            Log.Write("image rotation unsupported format: " + input);
            return false;
        }

        static BitmapImage LoadBitmapImageFromFile(string path, int decodeWidth, bool preservePixelFormat)
        {
            byte[] bytes = File.ReadAllBytes(path);
            MemoryStream ms = new MemoryStream(bytes, false);
            BitmapImage bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.StreamSource = ms;
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            if (decodeWidth > 0) bmp.DecodePixelWidth = decodeWidth;
            if (preservePixelFormat) bmp.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }

        bool RotateImageFileWpf(string input, double a, string ext)
        {
            string dir = Path.GetDirectoryName(input) ?? "";
            string tmp = Path.Combine(dir, "." + Path.GetFileNameWithoutExtension(input) + ".rot.tmp" + ext);
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            try
            {
                BitmapImage bmp = LoadBitmapImageFromFile(input, 0, true);
                BitmapSource rotated = bmp;
                if (a > 0.01)
                {
                    TransformedBitmap tb = new TransformedBitmap(bmp, new RotateTransform(a));
                    tb.Freeze();
                    rotated = tb;
                }
                BitmapEncoder encoder;
                if (ext == ".jpg" || ext == ".jpeg")
                {
                    JpegBitmapEncoder j = new JpegBitmapEncoder();
                    j.QualityLevel = 95;
                    encoder = j;
                }
                else if (ext == ".png") encoder = new PngBitmapEncoder();
                else if (ext == ".bmp") encoder = new BmpBitmapEncoder();
                else encoder = new TiffBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(rotated));
                using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                {
                    encoder.Save(fs);
                }
                if (!ReplaceFileWithBackup(input, tmp))
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                    return false;
                }
                Log.Write("image rotation saved: " + input + " angle=" + (int)a);
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("image rotation save failed: " + ex.Message);
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                return false;
            }
        }

        bool RotateImageFileFfmpeg(string input, double a, string ext)
        {
            string dir = Path.GetDirectoryName(input) ?? "";
            string tmp = Path.Combine(dir, "." + Path.GetFileNameWithoutExtension(input) + ".rot.tmp" + ext);
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            string ffmpeg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "ffmpeg.exe");
            if (!File.Exists(ffmpeg)) return false;
            string vf = a == 180 ? "hflip,vflip" : (a == 270 ? "transpose=2" : "transpose=1");
            string extra = ext == ".webp" ? "-c:v libwebp -quality 90" : "-c:v gif";
            string args = string.Format("-y -hide_banner -loglevel error -i \"{0}\" -vf \"{1}\" {2} \"{3}\"", input, vf, extra, tmp);
            try
            {
                if (!RunProcess(ffmpeg, args) || !File.Exists(tmp) || new FileInfo(tmp).Length <= 0)
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                    return false;
                }
                if (!ReplaceFileWithBackup(input, tmp))
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                    return false;
                }
                Log.Write("image rotation saved (ffmpeg): " + input + " angle=" + (int)a);
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("image rotation ffmpeg failed: " + ex.Message);
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                return false;
            }
        }

        static bool ReplaceFileWithBackup(string input, string tmp)
        {
            string bak = input + "." + Guid.NewGuid().ToString("N") + ".qlrot.bak";
            try
            {
                File.Move(input, bak);
                File.Move(tmp, input);
                try { File.Delete(bak); } catch { }
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("file replace failed: " + ex.Message);
                try { if (!File.Exists(input) && File.Exists(bak)) File.Move(bak, input); } catch { }
                return false;
            }
        }

        void SaveImageRotationNow()
        {
            if (closing || !isImage || imageRotateSaving) return;
            if (items == null || index < 0 || index >= items.Count) return;
            string input = items[index].Path;
            double a = ((angle % 360) + 360) % 360;
            if (a < 0.01 || string.IsNullOrEmpty(input) || !File.Exists(input)) return;
            BitmapSource oldDisplay = pic != null ? pic.Source as BitmapSource : null;
            BitmapSource newDisplay = null;
            try { newDisplay = RotateBitmapDeep(oldDisplay, a); } catch { }
            if (newDisplay != null)
            {
                // Switch the displayed bitmap in place before writing. Reloading the same path
                // after the write flashes/caches the old image; setting the independent rotated
                // bitmap here keeps the visual steady while the old file handle is released.
                pic.Source = newDisplay;
                pic.Width = newDisplay.PixelWidth;
                pic.Height = newDisplay.PixelHeight;
                angle = 0;
                ApplyRotation();
                RefreshPortraitButtons();
                oldDisplay = null;
                try { GC.Collect(); GC.WaitForPendingFinalizers(); } catch { }
            }
            imageRotateSaving = true;
            bool ok = false;
            try { ok = RotateImageFile(input, a); }
            catch (Exception ex) { Log.Write("image rotation failed: " + ex.Message); }
            imageRotateSaving = false;
            if (closing) return;
            if (!ok)
            {
                QuickDialog.Message(this, "旋转图片", "图片旋转写回失败。\n\n请确认文件未被其他程序占用，或该格式支持写回。");
                return;
            }
            if (newDisplay != null)
            {
                try
                {
                    long size = new FileInfo(input).Length;
                    imageInfo.Text = newDisplay.PixelWidth + " × " + newDisplay.PixelHeight + "   ·   " + AppInfo.FormatSize(size);
                }
                catch { }
            }
        }

        public void SetRotation(double degrees)
        {
            angle = degrees % 360;
            if (angle < 0) angle += 360;
            ApplyRotation();
            RefreshPortraitButtons();
        }

        void ApplyRotation()
        {
            RotateTransform rt = null;
            if (isImage)
            {
                rt = pic.LayoutTransform as RotateTransform;
                if (rt == null) { rt = new RotateTransform(angle); pic.LayoutTransform = rt; }
                else rt.Angle = angle;
            }
            else
            {
                rt = player.LayoutTransform as RotateTransform;
                if (rt == null) { rt = new RotateTransform(angle); player.LayoutTransform = rt; }
                else rt.Angle = angle;
            }

            // Refit the window to the rotated aspect ratio for images only. For videos, keep
            // the window bounds while the preview rotates: the user may click rotate several
            // times in a row, and the rotate button must stay in the same place. Black bars
            // are allowed until the rotated file is written and reopened, which uses the
            // new video dimensions in OnMediaOpened.
            try
            {
                if (isImage)
                {
                    int iw = 0, ih = 0;
                    BitmapSource bs = pic != null ? pic.Source as BitmapSource : null;
                    if (bs != null) { iw = bs.PixelWidth; ih = bs.PixelHeight; }
                    if (iw > 0 && ih > 0)
                    {
                        double a = ((angle % 360) + 360) % 360;
                        if (a == 90 || a == 270) { int t = iw; iw = ih; ih = t; }
                        AdjustWindowSize(iw, ih);
                    }
                }
            }
            catch
            {
            }
        }

        void AnimateWindowTo(double left, double top, double width, double height, int ms)
        {
            double sl = Left, st = Top, sw = Width, sh = Height;
            int start = Environment.TickCount;
            DispatcherTimer anim = new DispatcherTimer(DispatcherPriority.Render);
            anim.Interval = TimeSpan.FromMilliseconds(15);
            anim.Tick += delegate
            {
                double p = Math.Min(1.0, (Environment.TickCount - start) / (double)ms);
                double e = p * p * (3.0 - 2.0 * p);
                if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
                Left = sl + (left - sl) * e;
                Top = st + (top - st) * e;
                Width = sw + (width - sw) * e;
                Height = sh + (height - sh) * e;
                if (rootElement != null)
                {
                    rootElement.Width = Width;
                    rootElement.Height = Height;
                }
                if (p >= 1.0) anim.Stop();
            };
            anim.Start();
        }

        void FadeBar(UIElement el, bool show)
        {
            if (el == null) return;
            double target = show ? 1.0 : 0.0;
            if (Math.Abs(el.Opacity - target) < 0.01) return;
            DoubleAnimation fade = new DoubleAnimation(el.Opacity, target, TimeSpan.FromMilliseconds(160));
            el.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        void ToggleFullscreen()
        {
            if (rootElement == null) return;
            try
            {
                if (!isFullscreen)
                {
                    savedWindowRect = new Rect(Left, Top, Width, Height);
                    WindowState = WindowState.Normal;
                    Left = 0;
                    Top = 0;
                    Width = SystemParameters.PrimaryScreenWidth;
                    Height = SystemParameters.PrimaryScreenHeight;
                    Topmost = true;
                    AnimateWindowTo(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight, 320);
                    if (header != null)
                    {
                        Grid.SetRow(header, 1);
                        header.VerticalAlignment = VerticalAlignment.Top;
                        header.Visibility = Visibility.Visible;
                        header.Opacity = 0;
                        header.Height = 40;
                        header.Background = new SolidColorBrush(Theme.IsDark ? Color.FromRgb(0x2C, 0x2C, 0x2E) : Color.FromRgb(0xF2, 0xF2, 0xF7));
                    }
                    if (footer != null)
                    {
                        Grid.SetRow(footer, 1);
                        footer.VerticalAlignment = VerticalAlignment.Bottom;
                        footer.Visibility = Visibility.Visible;
                        footer.Opacity = 0;
                        footer.Height = 40;
                        footer.Background = new SolidColorBrush(Theme.IsDark ? Color.FromRgb(0x2C, 0x2C, 0x2E) : Color.FromRgb(0xF2, 0xF2, 0xF7));
                    }
                    if (stage != null)
                    {
                        Grid.SetRow(stage, 0);
                        Grid.SetRowSpan(stage, 3);
                    }
                    if (headerRow != null) headerRow.Height = new GridLength(0);
                    if (footerRow != null) footerRow.Height = new GridLength(0);
                }
                else
                {
                    Left = savedWindowRect.X;
                    Top = savedWindowRect.Y;
                    Width = savedWindowRect.Width;
                    Height = savedWindowRect.Height;
                    AnimateWindowTo(savedWindowRect.X, savedWindowRect.Y, savedWindowRect.Width, savedWindowRect.Height, 320);
                    if (header != null)
                    {
                        Grid.SetRow(header, 0);
                        header.VerticalAlignment = VerticalAlignment.Stretch;
                        header.BeginAnimation(UIElement.OpacityProperty, null);
                        header.Visibility = Visibility.Visible;
                        header.Opacity = 1;
                        header.Height = double.NaN;
                        header.Background = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
                    }
                    if (footer != null)
                    {
                        Grid.SetRow(footer, 2);
                        footer.VerticalAlignment = VerticalAlignment.Stretch;
                        footer.BeginAnimation(UIElement.OpacityProperty, null);
                        footer.Visibility = Visibility.Visible;
                        footer.Opacity = 1;
                        footer.Height = double.NaN;
                        footer.Background = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
                    }
                    if (stage != null)
                    {
                        Grid.SetRow(stage, 1);
                        Grid.SetRowSpan(stage, 1);
                    }
                    if (headerRow != null) headerRow.Height = new GridLength(52);
                    if (footerRow != null) footerRow.Height = new GridLength((isImage || isOffice) ? 0 : 58);
                    if (footer != null) footer.Visibility = (isImage || isOffice) ? Visibility.Collapsed : Visibility.Visible;
                }
                isFullscreen = !isFullscreen;
                rootElement.Width = Width;
                rootElement.Height = Height;
                if (contentScale != null)
                {
                    contentScale.ScaleX = 1;
                    contentScale.ScaleY = 1;
                }
                if (fullscreenBtn != null) fullscreenBtn.Content = isFullscreen ? "\uE73F" : "\uE740";
            }
            catch (Exception ex)
            {
                Log.Write("fullscreen toggle failed: " + ex.Message);
            }
        }

        void SeekBy(double seconds)
        {
            if (isImage) return;
            if (usingMpv && mpvPlayer != null)
            {
                mpvPlayer.SeekRelative(seconds);
                UpdateProgress();
                return;
            }
            if (!player.NaturalDuration.HasTimeSpan) return;
            double total = player.NaturalDuration.TimeSpan.TotalSeconds;
            if (total <= 0) return;
            double pos = player.Position.TotalSeconds + seconds;
            player.Position = TimeSpan.FromSeconds(Math.Max(0, Math.Min(total, pos)));
            UpdateProgress();
        }

        void UpdateTitleTooltip()
        {
            if (titleText == null) return;
            double available = titleText.ActualWidth;
            if (available <= 0 || string.IsNullOrEmpty(titleText.Text))
            {
                titleText.ToolTip = null;
                return;
            }
            try
            {
                System.Windows.Media.FormattedText ft = new System.Windows.Media.FormattedText(
                    titleText.Text,
                    System.Globalization.CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    new Typeface(titleText.FontFamily, titleText.FontStyle, titleText.FontWeight, titleText.FontStretch),
                    titleText.FontSize,
                    Brushes.Black,
                    1.0);
                titleText.ToolTip = ft.WidthIncludingTrailingWhitespace > available + 4 ? titleText.Text : null;
            }
            catch
            {
                titleText.ToolTip = titleText.Text;
            }
        }

        bool HitTestElement(FrameworkElement el, int x, int y)
        {
            if (el == null || !el.IsVisible) return false;
            try
            {
                Point tl = el.PointToScreen(new Point(0, 0));
                Point br = el.PointToScreen(new Point(el.ActualWidth, el.ActualHeight));
                return x >= tl.X && x <= br.X && y >= tl.Y && y <= br.Y;
            }
            catch
            {
                return false;
            }
        }

        void SeekFromMouse(MouseEventArgs e)
        {
            if (isImage) return;
            if (usingMpv && mpvPlayer != null)
            {
                double totalMpv = mpvPlayer.GetDuration() * 1000.0;
                if (totalMpv <= 0) return;
                double widthMpv = progressHost.ActualWidth;
                if (widthMpv <= 0) return;
                double xMpv = e.GetPosition(progressHost).X;
                double ratioMpv = Math.Max(0, Math.Min(1, xMpv / widthMpv));
                dragRatio = ratioMpv;
                UpdateProgressBar(ratioMpv);
                timeText.Text = FormatDuration(TimeSpan.FromMilliseconds(totalMpv * ratioMpv)) + " / " + FormatDuration(TimeSpan.FromMilliseconds(totalMpv));
                ShowBubble(ratioMpv, totalMpv);
                int nowMpv = Environment.TickCount;
                if (nowMpv - lastProgressSeekTick >= 140)
                {
                    lastProgressSeekTick = nowMpv;
                    mpvPlayer.SeekAbsolute(totalMpv * ratioMpv / 1000.0);
                }
                return;
            }
            if (!player.NaturalDuration.HasTimeSpan) return;
            double total = player.NaturalDuration.TimeSpan.TotalMilliseconds;
            if (total <= 0) return;
            double width = progressHost.ActualWidth;
            if (width <= 0) return;
            double x = e.GetPosition(progressHost).X;
            double ratio = Math.Max(0, Math.Min(1, x / width));

            // The thumb follows the cursor immediately; the video seek itself is throttled because
            // MediaElement repositioning can take hundreds of ms on 4K files.
            dragRatio = ratio;
            UpdateProgressBar(ratio);
            timeText.Text = FormatDuration(TimeSpan.FromMilliseconds(total * ratio)) + " / " + FormatDuration(TimeSpan.FromMilliseconds(total));
            ShowBubble(ratio, total);

            int now = Environment.TickCount;
            if (now - lastProgressSeekTick >= 140)
            {
                lastProgressSeekTick = now;
                player.Position = TimeSpan.FromMilliseconds(total * ratio);
            }
        }

        void ShowBubble(double ratio, double totalMs)
        {
            if (timeBubble == null || progressHost == null || rootElement == null) return;
            bubbleText.Text = FormatBubble(TimeSpan.FromMilliseconds(totalMs * ratio));
            timeBubble.Visibility = Visibility.Visible;
            timeBubble.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double bw = timeBubble.DesiredSize.Width;
            double bh = timeBubble.DesiredSize.Height;
            try
            {
                Point p = progressHost.TranslatePoint(new Point(progressHost.ActualWidth * ratio, 0), rootElement);
                double left = Math.Max(2, Math.Min(rootElement.ActualWidth - bw - 2, p.X - bw / 2));
                double top = Math.Max(2, p.Y - bh - 4);
                Canvas.SetLeft(timeBubble, left);
                Canvas.SetTop(timeBubble, top);
            }
            catch
            {
            }
        }

        void HideBubble()
        {
            if (timeBubble != null) timeBubble.Visibility = Visibility.Collapsed;
        }

        static string FormatBubble(TimeSpan t)
        {
            return string.Format("{0:00}:{1:00}.{2:00}", (int)t.TotalMinutes, t.Seconds, t.Milliseconds / 10);
        }

        void UpdateProgressBar(double ratio)
        {
            double width = progressHost.ActualWidth;
            trackFill.Width = width * ratio;
            trackThumb.Margin = new Thickness(Math.Max(0, width * ratio - 1.5), 0, 0, 0);
        }

        void UpdateProgress()
        {
            if (player == null || isImage) return;
            if (usingMpv && mpvPlayer != null)
            {
                if (!mpvLoaded)
                {
                    if (mpvPlayer.GetDuration() > 0.05 && mpvPlayer.GetPosition() > 0.01)
                    {
                        mpvLoaded = true;
                        OnMpvLoaded();
                    }
                    else if (Environment.TickCount - mpvStartTick > 12000)
                    {
                        OnMpvLoadFailed();
                    }
                    return;
                }
                double totalMpv = mpvPlayer.GetDuration() * 1000.0;
                double posMpv = mpvPlayer.GetPosition() * 1000.0;
                if (!draggingProgress)
                {
                    double ratioMpv = totalMpv > 0 ? Math.Max(0, Math.Min(1, posMpv / totalMpv)) : 0;
                    UpdateProgressBar(ratioMpv);
                }
                else if (dragRatio >= 0)
                {
                    UpdateProgressBar(dragRatio);
                    posMpv = totalMpv * dragRatio;
                }
                timeText.Text = FormatDuration(TimeSpan.FromMilliseconds(posMpv)) + " / " + FormatDuration(TimeSpan.FromMilliseconds(totalMpv));
                if (isPlaying && mpvPlayer.IsEof())
                {
                    isPlaying = false;
                    UpdatePlayGlyph();
                }
                return;
            }
            double total = 0;
            try { if (player.NaturalDuration.HasTimeSpan) total = player.NaturalDuration.TimeSpan.TotalMilliseconds; } catch { }
            double pos = 0;
            try { pos = player.Position.TotalMilliseconds; } catch { }
            if (!draggingProgress)
            {
                double ratio = total > 0 ? Math.Max(0, Math.Min(1, pos / total)) : 0;
                UpdateProgressBar(ratio);
            }
            else if (dragRatio >= 0)
            {
                UpdateProgressBar(dragRatio);
                pos = total * dragRatio;
            }
            timeText.Text = FormatDuration(TimeSpan.FromMilliseconds(pos)) + " / " + FormatDuration(TimeSpan.FromMilliseconds(total));
            if (isAudio && audioDurationText != null)
            {
                audioDurationText.Text = "\u65F6\u95F4\uFF1A" + (total > 0 ? FormatDuration(TimeSpan.FromMilliseconds(total)) : "--:--");
            }
        }
        static string FormatDuration(TimeSpan t)
        {
            if (t.TotalHours >= 1)
            {
                return string.Format("{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds);
            }
            return string.Format("{0}:{1:00}", t.Minutes, t.Seconds);
        }


        void OnTrimClick()
        {
            EnterTrimMode();
        }

        public void BeginTrim()
        {
            EnterTrimMode();
        }

        void EnterTrimMode()
        {
            if (isImage) return;
            TimeSpan dur = TimeSpan.Zero;
            try { if (player.NaturalDuration.HasTimeSpan) dur = player.NaturalDuration.TimeSpan; } catch { }
            if (dur.TotalSeconds < 2)
            {
                Log.Write("trim: no duration yet, ignored");
                return;
            }

            trimMode = true;
            trimTotal = dur.TotalSeconds;
            trimStart = 0;
            trimEnd = trimTotal;
            trimDrag = 0;
            trimWasPlaying = isPlaying;
            try { player.Pause(); } catch { }
            isPlaying = false;
            UpdatePlayGlyph();
            normalButtons.Visibility = Visibility.Collapsed;
            trimButtons.Visibility = Visibility.Visible;
            videoControls.Visibility = Visibility.Collapsed;
            trimPanel.Visibility = Visibility.Visible;
            StartTrimThumbnails(items[index].Path);
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate { UpdateTrimLayout(); }));
        }

        void ExitTrimMode()
        {
            if (!trimMode) return;
            trimMode = false;
            trimDrag = 0;
            HideBubble();
            HideFramePreview();
            normalButtons.Visibility = Visibility.Visible;
            trimButtons.Visibility = Visibility.Collapsed;
            videoControls.Visibility = Visibility.Visible;
            trimPanel.Visibility = Visibility.Collapsed;
            if (trimWasPlaying)
            {
                try { player.Play(); } catch { }
                isPlaying = true;
                UpdatePlayGlyph();
            }
        }

        void StartTrimThumbnails(string path)
        {
            if (trimThumbCache != null && trimThumbPath == path)
            {
                if (trimThumbs != null) trimThumbs.Source = trimThumbCache;
                return;
            }
            string p = path;
            System.Threading.Thread t = new System.Threading.Thread(delegate()
            {
                Log.Write("trim thumbs start: " + p);
                BitmapSource strip = Filmstrip.Build(p, 12, 200);
                Log.Write("trim thumbs result: " + (strip == null ? "null" : strip.PixelWidth + "x" + strip.PixelHeight));
                if (strip == null) return;
                Dispatcher.BeginInvoke(new Action(delegate()
                {
                    trimThumbCache = strip;
                    trimThumbPath = p;
                    if (trimThumbs != null) trimThumbs.Source = strip;
                    Log.Write("trim thumbs set to image");
                }));
            });
            t.SetApartmentState(System.Threading.ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
        }

        static BitmapSource BuildFilmstrip(string path, int count, int height)
        {
            MediaPlayer mp = new MediaPlayer();
            System.Threading.ManualResetEvent opened = new System.Threading.ManualResetEvent(false);
            bool failed = false;
            mp.MediaOpened += delegate { opened.Set(); };
            mp.MediaFailed += delegate { failed = true; opened.Set(); };
            try { mp.Open(new Uri(path)); }
            catch { return null; }
            if (!opened.WaitOne(8000)) { try { mp.Close(); } catch { } return null; }
            if (failed) { try { mp.Close(); } catch { } return null; }

            TimeSpan dur = TimeSpan.Zero;
            try { if (mp.NaturalDuration.HasTimeSpan) dur = mp.NaturalDuration.TimeSpan; } catch { }
            if (dur.TotalSeconds < 1) { try { mp.Close(); } catch { } return null; }

            int tw = Math.Max(64, height * 16 / 9);
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                for (int i = 0; i < count; i++)
                {
                    double sec = dur.TotalSeconds * (i + 0.5) / count;
                    try
                    {
                        mp.Position = TimeSpan.FromSeconds(sec);
                        mp.Play();
                        System.Threading.Thread.Sleep(160);
                        dc.DrawVideo(mp, new Rect(i * tw, 0, tw, height));
                        mp.Pause();
                    }
                    catch { }
                }
            }

            RenderTargetBitmap rtb = new RenderTargetBitmap(count * tw, height, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            try { mp.Close(); } catch { }
            return rtb;
        }

        void UpdateTrimLayout()
        {
            if (!trimMode || trimCanvas == null) return;
            double w = Math.Max(1, trimCanvas.ActualWidth);
            if (w <= 1) return;
            double total = Math.Max(0.1, trimTotal);
            double sx = Math.Max(0, Math.Min(w, trimStart / total * w));
            double ex = Math.Max(0, Math.Min(w, trimEnd / total * w));
            if (ex < sx + 4) ex = sx + 4;

            Canvas.SetLeft(trimTrackBg, 0);
            trimTrackBg.Width = w;
            if (trimThumbs != null)
            {
                trimThumbs.Width = w;
            }
            Canvas.SetLeft(trimMaskLeft, 0);
            trimMaskLeft.Width = Math.Max(0, sx);
            Canvas.SetLeft(trimMaskRight, ex);
            trimMaskRight.Width = Math.Max(0, w - ex);
            Canvas.SetLeft(trimSelection, sx);
            trimSelection.Width = Math.Max(4, ex - sx);
            Canvas.SetLeft(trimStartHandle, Math.Max(0, sx - 6.5));
            Canvas.SetLeft(trimEndHandle, Math.Min(w - 13, ex - 6.5));
            trimRangeText.Text = "选中 " + FormatDuration(TimeSpan.FromSeconds(trimEnd - trimStart));
        }

        void OnTrimMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (!trimMode) return;
            double x = e.GetPosition(trimCanvas).X;
            double w = Math.Max(1, trimCanvas.ActualWidth);
            double total = Math.Max(0.1, trimTotal);
            double sx = trimStart / total * w;
            double ex = trimEnd / total * w;

            if (Math.Abs(x - sx) <= 10) trimDrag = 1;
            else if (Math.Abs(x - ex) <= 10) trimDrag = 2;
            else
            {
                // click inside the track: seek to that frame
                trimDrag = 0;
                try { player.Position = TimeSpan.FromSeconds(Math.Max(0, Math.Min(trimTotal, x / w * total))); } catch { }
                return;
            }
            trimCanvas.CaptureMouse();
            e.Handled = true;
        }

        void OnTrimMouseMove(object sender, MouseEventArgs e)
        {
            if (!trimMode || trimDrag == 0 || e.LeftButton != MouseButtonState.Pressed) return;
            double w = Math.Max(1, trimCanvas.ActualWidth);
            double total = Math.Max(0.1, trimTotal);
            double t = Math.Max(0, Math.Min(total, e.GetPosition(trimCanvas).X / w * total));
            if (trimDrag == 1)
            {
                trimStart = Math.Min(t, trimEnd - 0.5);
                if (trimStart < 0) trimStart = 0;
            }
            else if (trimDrag == 2)
            {
                trimEnd = Math.Max(t, trimStart + 0.5);
                if (trimEnd > total) trimEnd = total;
            }
            UpdateTrimLayout();

            // Seeking a MediaElement is expensive (especially 4K); throttle scrubbing to ~8 fps.
            int now = Environment.TickCount;
            if (now - lastTrimSeekTick >= 60)
            {
                lastTrimSeekTick = now;
                try { player.Position = TimeSpan.FromSeconds(trimDrag == 1 ? trimStart : trimEnd); } catch { }
            }

            double x2 = (trimDrag == 1 ? trimStart : trimEnd) / total * w;
            ShowTrimBubble(x2, trimDrag == 1 ? trimStart : trimEnd);
            ShowFramePreview(trimDrag == 1 ? trimStart : trimEnd);
        }

        void ShowFramePreview(double seconds)
        {
            if (trimFramePreview == null || trimThumbCache == null || trimTotal <= 0) return;
            int count = 12;
            int fw = trimThumbCache.PixelWidth / count;
            int fh = trimThumbCache.PixelHeight;
            if (fw <= 0 || fh <= 0) return;
            int idx = (int)Math.Floor(seconds / trimTotal * count);
            if (idx < 0) idx = 0;
            if (idx >= count) idx = count - 1;
            CroppedBitmap cb = new CroppedBitmap(trimThumbCache, new Int32Rect(idx * fw, 0, fw, fh));
            cb.Freeze();
            trimFramePreview.Source = cb;
            trimFramePreview.Visibility = Visibility.Visible;
        }

        void HideFramePreview()
        {
            if (trimFramePreview != null) trimFramePreview.Visibility = Visibility.Collapsed;
        }

        void ShowTrimBubble(double canvasX, double seconds)
        {
            if (timeBubble == null || trimCanvas == null || rootElement == null) return;
            bubbleText.Text = FormatBubble(TimeSpan.FromSeconds(seconds));
            timeBubble.Visibility = Visibility.Visible;
            timeBubble.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double bw = timeBubble.DesiredSize.Width;
            double bh = timeBubble.DesiredSize.Height;
            try
            {
                Point p = trimCanvas.TranslatePoint(new Point(canvasX, 0), rootElement);
                double left = Math.Max(2, Math.Min(rootElement.ActualWidth - bw - 2, p.X - bw / 2));
                double top = Math.Max(2, p.Y - bh - 8);
                Canvas.SetLeft(timeBubble, left);
                Canvas.SetTop(timeBubble, top);
            }
            catch
            {
            }
        }

        void OnTrimMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (trimDrag != 0)
            {
                // final precise seek when the drag ends
                try { player.Position = TimeSpan.FromSeconds(trimDrag == 1 ? trimStart : trimEnd); } catch { }
            }
            trimDrag = 0;
            trimCanvas.ReleaseMouseCapture();
            HideBubble();
            HideFramePreview();
        }

        void OnTrimDone()
        {
            if (!trimMode) return;
            if (trimEnd - trimStart < 0.5)
            {
                MessageBox.Show(this, "选取的片段太短。", "裁剪", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string input = items[index].Path;
            suppressDeactivate = true;
            try
            {
                TrimSaveDialog dlg = new TrimSaveDialog(Path.GetFileName(input));
                dlg.Owner = this;
                if (dlg.ShowDialog() != true) return;

                string output;
                bool overwrite = dlg.Mode == 1;
                if (overwrite)
                {
                    output = Path.Combine(Path.GetDirectoryName(input) ?? "",
                        Path.GetFileNameWithoutExtension(input) + ".trim.tmp" + Path.GetExtension(input));
                }
                else
                {
                    SaveFileDialog save = new SaveFileDialog();
                    save.FileName = Path.GetFileNameWithoutExtension(input) + "-1" + Path.GetExtension(input);
                    save.Filter = "视频文件|*" + Path.GetExtension(input) + "|所有文件|*.*";
                    save.InitialDirectory = Path.GetDirectoryName(input) ?? "";
                    if (save.ShowDialog(this) != true) return;
                    output = save.FileName;
                }

                double s = trimStart;
                double e = trimEnd;
                ExitTrimMode();
                RunTrim(input, s, e, output, overwrite);
            }
            finally
            {
                suppressDeactivate = false;
            }
        }

        void RunTrim(string input, double start, double end, string output, bool overwrite)
        {
            string ffmpeg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "ffmpeg.exe");
            if (!File.Exists(ffmpeg))
            {
                MessageBox.Show(this, "缺少 tools\\ffmpeg.exe，无法裁剪视频。", "调整视频长度", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                try { player.Pause(); } catch { }
                try { player.Close(); } catch { }

                string args = string.Format(
                    "-y -hide_banner -loglevel error -ss {0:0.###} -to {1:0.###} -i \"{2}\" -c copy -avoid_negative_ts make_zero \"{3}\"",
                    start, end, input, output);

                if (!RunProcess(ffmpeg, args))
                {
                    // fallback to a re-encode when stream copy fails
                    string cpuVideo = "-c:v libx264 -preset veryfast -crf 20";
                    string gpu = GpuAcceleration.ResolveEncoder(ffmpeg);
                    string video = gpu != null ? GpuAcceleration.EncoderOptions(gpu) : cpuVideo;
                    args = string.Format(
                        "-y -hide_banner -loglevel error -ss {0:0.###} -to {1:0.###} -i \"{2}\" {3} -c:a aac \"{4}\"",
                        start, end, input, video, output);
                    bool ok = RunProcess(ffmpeg, args);
                    if (!ok && gpu != null)
                    {
                        Log.Write("trim gpu failed, retrying on cpu: " + input);
                        args = string.Format(
                            "-y -hide_banner -loglevel error -ss {0:0.###} -to {1:0.###} -i \"{2}\" {3} -c:a aac \"{4}\"",
                            start, end, input, cpuVideo, output);
                        ok = RunProcess(ffmpeg, args);
                    }
                    if (!ok)
                    {
                        MessageBox.Show(this, "裁剪失败，ffmpeg 没能生成文件。", "调整视频长度", MessageBoxButton.OK, MessageBoxImage.Error);
                        try { if (File.Exists(output)) File.Delete(output); } catch { }
                        LoadItem(index);
                        return;
                    }
                }

                if (overwrite)
                {
                    string backup = input + ".bak";
                    try
                    {
                        if (File.Exists(backup)) File.Delete(backup);
                        File.Move(input, backup);
                        File.Move(output, input);
                        File.Delete(backup);
                    }
                    catch (Exception ex)
                    {
                        Log.Write("replace original failed: " + ex.Message);
                        try { if (File.Exists(backup) && !File.Exists(input)) File.Move(backup, input); } catch { }
                        MessageBox.Show(this, "原文件替换失败：" + ex.Message, "调整视频长度", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                    LoadItem(index);
                }
                else
                {
                    Log.Write("trim saved: " + output);
                    LoadItem(index);
                }
            }
            catch (Exception ex)
            {
                Log.Write("trim failed: " + ex);
                MessageBox.Show(this, "裁剪出错：" + ex.Message, "调整视频长度", MessageBoxButton.OK, MessageBoxImage.Error);
                LoadItem(index);
            }
        }

        void StartRotationSave(string input, double a, bool forceCpu = false)
        {
            if (rotationInProgress || converting) return;
            string ffmpeg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "ffmpeg.exe");
            if (!File.Exists(ffmpeg))
            {
                QuickDialog.Message(this, "旋转视频", "没有找到 ffmpeg，无法旋转视频。");
                return;
            }
            string dir = Path.GetDirectoryName(input) ?? "";
            string tmp = Path.Combine(dir, "." + Path.GetFileNameWithoutExtension(input) + ".rot.tmp" + Path.GetExtension(input));
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            string vf = a == 180 ? "hflip,vflip" : (a == 270 ? "transpose=2" : "transpose=1");
            string ext = Path.GetExtension(input).ToLowerInvariant();
            bool x264Like = ext == ".mp4" || ext == ".m4v" || ext == ".mov" || ext == ".mkv";
            rotationInProgress = true;
            int gen = ++rotationGeneration;
            rotationTempPath = tmp;
            if (rotationPromptTimer != null) rotationPromptTimer.Stop();
            try { if (openWatchdog != null) openWatchdog.Stop(); } catch { }
            try { player.Stop(); player.Close(); } catch { }
            try { if (mpvPlayer != null) StopMpv(); } catch { }
            if (mpvHost != null) mpvHost.Visibility = Visibility.Collapsed;
            if (videoBox != null) videoBox.Visibility = Visibility.Collapsed;
            if (loadingText != null) loadingText.Visibility = Visibility.Collapsed;
            if (errorPanel != null) errorPanel.Visibility = Visibility.Collapsed;
            rotationTotal = 0;
            try { rotationTotal = Filmstrip.GetDuration(input); } catch { }
            rotationBar.IsIndeterminate = rotationTotal <= 0.5;
            rotationBar.Value = 0;
            rotationText.Text = "正在旋转视频（" + (int)a + "°）…";
            if (rotationPanel != null) rotationPanel.Visibility = Visibility.Visible;
            if (rotateBtn != null) rotateBtn.IsEnabled = false;

            string gpu = (x264Like && !forceCpu) ? GpuAcceleration.ResolveEncoder(ffmpeg) : null;
            rotationGpuAttempt = gpu != null;
            string args;
            if (gpu != null)
            {
                args = string.Format(
                    "-y -hide_banner -loglevel error -nostdin -progress pipe:1 -i \"{0}\" -vf \"{1},format=yuv420p\" {2} -c:a copy \"{3}\"",
                    input, vf, GpuAcceleration.EncoderOptions(gpu), tmp);
            }
            else
            {
                args = string.Format(
                    "-y -hide_banner -loglevel error -nostdin -progress pipe:1 -i \"{0}\" -vf \"{1}\"{2} -threads 2 -c:a copy \"{3}\"",
                    input, vf, x264Like ? " -preset veryfast" : "", tmp);
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(ffmpeg, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                Process p = new Process();
                p.StartInfo = psi;
                p.EnableRaisingEvents = true;
                p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    string line = e.Data.Trim();
                    if (!line.StartsWith("out_time_ms=") && !line.StartsWith("out_time_us=")) return;
                    long us;
                    if (!long.TryParse(line.Substring(line.IndexOf('=') + 1), out us) || us <= 0) return;
                    double sec = us / 1000000.0;
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (gen != rotationGeneration || rotationTotal <= 0.5) return;
                        double pct = Math.Max(0, Math.Min(99, sec / rotationTotal * 100));
                        rotationBar.IsIndeterminate = false;
                        rotationBar.Value = pct;
                        rotationText.Text = "正在旋转视频（" + (int)a + "°）… " + (int)pct + "%";
                    }));
                };
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
                {
                    if (e.Data != null) Log.Write("rotate: " + e.Data);
                };
                p.Exited += delegate
                {
                    int code = -1;
                    try { code = p.ExitCode; } catch { }
                    Dispatcher.BeginInvoke(new Action(delegate { OnRotationExited(gen, code, tmp, input, a); }));
                };
                rotationProcess = p;
                p.Start();
                try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                Log.Write("rotation start: " + input + " angle=" + a + " encoder=" + (gpu == null ? "cpu/libx264" : gpu) +
                          (gpu == null && x264Like ? " preset=veryfast" : "") + " priority=below normal");
            }
            catch (Exception ex)
            {
                rotationInProgress = false;
                rotationGpuAttempt = false;
                rotationProcess = null;
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                if (rotationPanel != null) rotationPanel.Visibility = Visibility.Collapsed;
                if (rotateBtn != null) rotateBtn.IsEnabled = true;
                Log.Write("rotation start failed: " + ex.Message);
                QuickDialog.Message(this, "旋转视频", "旋转视频失败：" + ex.Message);
                LoadItem(index);
            }
        }

        void OnRotationExited(int gen, int code, string tmp, string input, double a)
        {
            if (gen != rotationGeneration) return;
            Process p = rotationProcess;
            rotationProcess = null;
            if (p != null) { try { p.Dispose(); } catch { } }
            rotationInProgress = false;
            rotationTempPath = null;
            bool ok = false;
            if (code == 0 && File.Exists(tmp) && new FileInfo(tmp).Length > 0)
            {
                string bak = input + "." + Guid.NewGuid().ToString("N") + ".qlrot.bak";
                try
                {
                    File.Move(input, bak);
                    File.Move(tmp, input);
                    ok = true;
                    try { File.Delete(bak); } catch { }
                    Log.Write("rotation saved: " + input + " angle=" + a);
                }
                catch (Exception ex)
                {
                    Log.Write("rotation save failed: " + ex.Message);
                    try { if (!File.Exists(input) && File.Exists(bak)) File.Move(bak, input); } catch { }
                }
            }
            else
            {
                Log.Write("rotation ffmpeg failed: " + input + " exit=" + code);
            }
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            if (rotationPanel != null) rotationPanel.Visibility = Visibility.Collapsed;
            if (rotateBtn != null) rotateBtn.IsEnabled = true;
            if (closing) return;
            if (!ok && rotationGpuAttempt)
            {
                Log.Write("rotation gpu failed, retrying on cpu: " + input);
                rotationGpuAttempt = false;
                StartRotationSave(input, a, true);
                return;
            }
            bool current = items != null && index >= 0 && index < items.Count &&
                           string.Equals(items[index].Path, input, StringComparison.OrdinalIgnoreCase);
            if (!ok)
            {
                QuickDialog.Message(this, "旋转视频", "旋转视频失败。\n\n请确认视频没有被其他程序占用，或该格式支持旋转写入。");
            }
            if (current)
            {
                angle = 0;
                ApplyRotation();
                LoadItem(index);
            }
        }

        void CancelRotation()
        {
            if (rotationPromptTimer != null) rotationPromptTimer.Stop();
            if (!rotationInProgress) return;
            rotationGeneration++;
            rotationInProgress = false;
            Process p = rotationProcess;
            rotationProcess = null;
            if (p != null)
            {
                try { if (!p.HasExited) p.Kill(); } catch { }
                try { p.Dispose(); } catch { }
            }
            string tmp = rotationTempPath;
            rotationTempPath = null;
            if (!string.IsNullOrEmpty(tmp))
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
            if (rotationPanel != null) rotationPanel.Visibility = Visibility.Collapsed;
            if (rotateBtn != null) rotateBtn.IsEnabled = true;
            Log.Write("rotation cancelled");
        }

        static bool RunProcess(string exe, string args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardError = true;
                psi.RedirectStandardOutput = true;
                using (Process p = Process.Start(psi))
                {
                    string err = p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    if (p.ExitCode != 0)
                    {
                        Log.Write("ffmpeg exit " + p.ExitCode + ": " + err);
                        return false;
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                Log.Write("RunProcess failed: " + ex.Message);
                return false;
            }
        }

        void SyncSelectionFromExplorer()
        {
            if (closing || trimMode || IsRotationBusyOrPrompting() || explorerWindow == IntPtr.Zero) return;
            try
            {
                bool active = Native.GetForegroundWindow() == explorerWindow;
                if (!active)
                {
                    Native.POINT p;
                    if (Native.GetCursorPos(out p))
                    {
                        IntPtr under = Native.WindowFromPoint(p);
                        if (under != IntPtr.Zero && Native.GetAncestor(under, 2) == explorerWindow) active = true;
                    }
                }
                if (!active) return;
                ShellWindowKind kind = ShellContext.GetShellWindowKind(explorerWindow);
                if (kind == ShellWindowKind.None) return;
                List<VideoItem> vids = ShellContext.GetSelectedVideos(explorerWindow, kind);
                if (vids == null || vids.Count == 0) return;
                List<string> shown = PreviewedPaths;
                if (shown.Count == vids.Count)
                {
                    bool same = true;
                    for (int i = 0; i < vids.Count; i++)
                    {
                        if (!string.Equals(shown[i], vids[i].Path, StringComparison.OrdinalIgnoreCase)) { same = false; break; }
                    }
                    if (same) return;
                }
                Log.Write("selection sync: switching preview to " + vids[0].Path);
                Retarget(vids);
            }
            catch (Exception ex)
            {
                Log.Write("selection sync failed: " + ex.Message);
            }
        }

        public void RequestClose()
        {
            if (closing) return;
            HandOffPendingImageRotation();
            StopImageRotationTimer();
            CancelRotation();
            closing = true;
            try { player.Pause(); } catch { }
            AnimateClose();
        }

        void AnimateClose()
        {
            try
            {
                if (contentScale == null)
                {
                    try { Close(); } catch { }
                    return;
                }
                BeginAnimation(OpacityProperty, null);
                RunContentScaleAnimation(contentScale.ScaleX, startScale, 170, true);
            }
            catch
            {
                try { Close(); } catch { }
            }
        }
    }
}

