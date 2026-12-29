using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shell;
using ArtCore.Archive.Core;

namespace ArtCore.Archive
{
    /// <summary>Colours of the theme as WPF brushes, the styles of the controls, small builders.</summary>
    static class Ui
    {
        public static ThemeDef Theme { get; private set; } = null!;
        public static readonly FontFamily Icons = new FontFamily(new Uri("pack://application:,,,/"), "./fonts/#Font Awesome 6 Free Solid");

        public static Color Rgb(int v) => Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);

        public static SolidColorBrush Brush(int v)
        {
            var b = new SolidColorBrush(Rgb(v));
            b.Freeze();
            return b;
        }

        public static void SetTheme(ThemeDef t)
        {
            Theme = t;
            var r = Application.Current.Resources;
            foreach (var k in ThemeDef.Keys) r["c." + k] = Brush(t[k]);
            // a scroll bar's thumb: the secondary colour, half transparent
            var m = Rgb(t["muted"]);
            r["c.thumb"] = new SolidColorBrush(Color.FromArgb(110, m.R, m.G, m.B));
            var a = Rgb(t["accentText"]);
            r["c.statusHover"] = new SolidColorBrush(Color.FromArgb(56, a.R, a.G, a.B));
            r["c.thumbHover"] = new SolidColorBrush(Color.FromArgb(190, m.R, m.G, m.B));
        }

        public static void LoadStyles() => Application.Current.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(Styles));

        // ------------------------------------------------------------------ builders

        public static T Fg<T>(this T e, string key) where T : FrameworkElement { e.SetResourceReference(e is Control ? Control.ForegroundProperty : TextBlock.ForegroundProperty, "c." + key); return e; }

        public static T Bg<T>(this T e, string key) where T : FrameworkElement
        {
            e.SetResourceReference(e is Panel ? Panel.BackgroundProperty : e is Border ? Border.BackgroundProperty : Control.BackgroundProperty, "c." + key);
            return e;
        }

        public static Border Line(this Border e, Thickness t, string key = "border")
        {
            e.BorderThickness = t;
            e.SetResourceReference(Border.BorderBrushProperty, "c." + key);
            return e;
        }

        public static T At<T>(this T e, int row, int col = 0) where T : UIElement { Grid.SetRow(e, row); Grid.SetColumn(e, col); return e; }
        public static T DockTo<T>(this T e, Dock d) where T : UIElement { DockPanel.SetDock(e, d); return e; }
        public static T InChrome<T>(this T e) where T : UIElement { WindowChrome.SetIsHitTestVisibleInChrome(e, true); return e; }

        public static TextBlock Label(string text, string color = "text", double size = 12.5) =>
            new TextBlock { Text = text, FontSize = size, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }.Fg(color);

        public static TextBlock Icon(string glyph, string color = "muted", double size = 14) =>
            new TextBlock { Text = glyph, FontFamily = Icons, FontSize = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center }.Fg(color);

        public static Button IconButton(string glyph, string tip, Action click, double size = 14, double w = 32, double h = 30)
        {
            var b = new Button { Content = Icon(glyph, "text", size), ToolTip = tip, Width = w, Height = h, Focusable = false, Style = Find("Flat") };
            b.Click += (s, e) => click();
            return b;
        }

        public static Button TextButton(string text, Action click, bool primary = false)
        {
            var b = new Button { Content = text, MinWidth = 88, Height = 30, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(8, 0, 0, 0), Style = Find(primary ? "Primary" : "Plain") };
            b.Click += (s, e) => click();
            return b;
        }

        public static ToggleButton Toggle(object content, string tip, bool on, Action<bool> change, double w = 26, double h = 24)
        {
            var b = new ToggleButton { Content = content, ToolTip = tip, IsChecked = on, Width = w, Height = h, Focusable = false, Style = Find("Toggle") };
            b.Click += (s, e) => change(b.IsChecked == true);
            return b;
        }

        /// <summary>A small heading in capitals: "OPEN EDITORS".</summary>
        public static TextBlock Head(string text)
        {
            var t = Label(text.ToUpper(), "muted", 11);
            t.FontWeight = FontWeights.SemiBold;
            return t;
        }

        /// <summary>A shortcut on a key of its own ground.</summary>
        public static Border KeyCap(string keys) =>
            new Border { CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1, 6, 2), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = keys, FontFamily = new FontFamily("Consolas"), FontSize = 11 }.Fg("muted") }.Bg("hover");

        /// <summary>A few choices side by side, one is on.</summary>
        public static Border Segments(params (string title, bool on, Action act)[] parts)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var p in parts)
            {
                var b = new Button { Content = Label(p.title, p.on ? "accentText" : "text", 12), Style = Find("Flat"), Height = 24, Padding = new Thickness(9, 0, 9, 0), Focusable = false };
                if (p.on) b.Bg("accent");
                b.Click += (s, e) => p.act();
                row.Children.Add(b);
            }
            return new Border { Child = row, CornerRadius = new CornerRadius(6), Padding = new Thickness(1) }.Line(new Thickness(1));
        }

        /// <summary>A button of the bar: a coloured icon and a word.</summary>
        public static Button ToolButton(string glyph, int color, string text, Action click, bool primary = false)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var i = Icon(glyph, "accentText", 14);
            if (!primary) i.Foreground = Brush(color);
            i.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(i);
            var t = Label(text, primary ? "accentText" : "text", 13);
            row.Children.Add(t);
            var b = new Button { Content = row, Height = 34, Padding = new Thickness(13, 0, 14, 0), Margin = new Thickness(0, 0, 7, 0), Style = Find(primary ? "Primary" : "Tool"), Focusable = false };
            b.Click += (s, e) => click();
            return b;
        }

        /// <summary>The sign of the button that makes a window large.</summary>
        public static Border Box()
        {
            var b = new Border { Width = 10, Height = 10, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(1), SnapsToDevicePixels = true };
            b.SetResourceReference(Border.BorderBrushProperty, "c.muted");
            return b;
        }

        public static Style Find(string key) => (Style)Application.Current.FindResource(key);

        /// <summary>Icons of the kinds of files: the same colours in both themes.</summary>
        public static (string glyph, int color) KindIcon(string kind)
        {
            switch (kind)
            {
                case "folder": return (Fa.Folder, 0xe8a33a);
                case "audio": return (Fa.FileAudio, 0x8b5cf6);
                case "video": return (Fa.FileVideo, 0xe11d48);
                case "image": return (Fa.FileImage, 0x0ea5e9);
                case "code": return (Fa.FileCode, 0x3b82f6);
                case "data": return (Fa.Database, 0x059669);
                case "text": return (Fa.FileLines, 0x7487a0);
                case "doc": return (Fa.FileLines, 0xe2702a);
                case "app": return (Fa.Cube, 0x14a3a3);
                case "font": return (Fa.Font, 0xb45309);
                case "archive": return (Fa.FileZipper, 0xd9252f);
                default: return (Fa.File, 0x8a94a3);
            }
        }

        // ------------------------------------------------------------------ styles

        const string Styles = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style x:Key='Flat' TargetType='Button'>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Foreground' Value='{DynamicResource c.text}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Border x:Name='b' Background='{TemplateBinding Background}' CornerRadius='6'>
        <ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center' Margin='{TemplateBinding Padding}'/></Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource c.hover}'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.4'/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Caption' TargetType='Button' BasedOn='{StaticResource Flat}'>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Border x:Name='b' Background='Transparent'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
      <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource c.hover}'/></Trigger></ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='CaptionClose' TargetType='Button' BasedOn='{StaticResource Flat}'>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Border x:Name='b' Background='Transparent'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
      <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='#FFC42B1C'/></Trigger></ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Plain' TargetType='Button'>
    <Setter Property='Foreground' Value='{DynamicResource c.text}'/>
    <Setter Property='Background' Value='{DynamicResource c.hover}'/>
    <Setter Property='BorderBrush' Value='{DynamicResource c.border}'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='6'>
        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' Margin='{TemplateBinding Padding}'/></Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource c.muted}'/></Trigger>
        <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource c.accent}'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Primary' TargetType='Button' BasedOn='{StaticResource Plain}'>
    <Setter Property='Foreground' Value='{DynamicResource c.accentText}'/>
    <Setter Property='Background' Value='{DynamicResource c.accent}'/>
    <Setter Property='BorderBrush' Value='{DynamicResource c.accent}'/>
  </Style>
  <Style x:Key='Toggle' TargetType='ToggleButton'>
    <Setter Property='Foreground' Value='{DynamicResource c.muted}'/>
    <Setter Property='FontSize' Value='11.5'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ToggleButton'>
      <Border x:Name='b' Background='Transparent' CornerRadius='4'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource c.hover}'/></Trigger>
        <Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource c.accent}'/><Setter Property='Foreground' Value='{DynamicResource c.accentText}'/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='CheckBox'>
    <Setter Property='Foreground' Value='{DynamicResource c.text}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'>
      <DockPanel Background='Transparent'>
        <Border x:Name='b' Width='17' Height='17' CornerRadius='4' BorderThickness='1' BorderBrush='{DynamicResource c.muted}' Background='{DynamicResource c.field}' VerticalAlignment='Center'>
          <Path x:Name='t' Visibility='Collapsed' Data='M3,7.5 L6.2,10.8 L12,4.4' Stroke='{DynamicResource c.accentText}' StrokeThickness='2' StrokeStartLineCap='Round' StrokeEndLineCap='Round'/></Border>
        <ContentPresenter Margin='8,0,0,0' VerticalAlignment='Center'/></DockPanel>
      <ControlTemplate.Triggers>
        <Trigger Property='IsChecked' Value='True'><Setter TargetName='t' Property='Visibility' Value='Visible'/>
          <Setter TargetName='b' Property='Background' Value='{DynamicResource c.accent}'/><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource c.accent}'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='RadioButton'>
    <Setter Property='Foreground' Value='{DynamicResource c.text}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'>
      <DockPanel Background='Transparent'>
        <Border x:Name='b' Width='17' Height='17' CornerRadius='9' BorderThickness='1' BorderBrush='{DynamicResource c.muted}' Background='{DynamicResource c.field}' VerticalAlignment='Center'>
          <Ellipse x:Name='t' Width='7' Height='7' Fill='{DynamicResource c.accentText}' Visibility='Collapsed'/></Border>
        <ContentPresenter Margin='8,0,0,0' VerticalAlignment='Center'/></DockPanel>
      <ControlTemplate.Triggers>
        <Trigger Property='IsChecked' Value='True'><Setter TargetName='t' Property='Visibility' Value='Visible'/>
          <Setter TargetName='b' Property='Background' Value='{DynamicResource c.accent}'/><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource c.accent}'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='Slider'>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Slider'>
      <Grid Height='20' Background='Transparent'>
        <Border Height='4' CornerRadius='2' Background='{DynamicResource c.border}' VerticalAlignment='Center'/>
        <Track x:Name='PART_Track'>
          <Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge' Opacity='0' Focusable='False'/></Track.DecreaseRepeatButton>
          <Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge' Opacity='0' Focusable='False'/></Track.IncreaseRepeatButton>
          <Track.Thumb><Thumb Width='12' Height='18'><Thumb.Template><ControlTemplate TargetType='Thumb'><Border CornerRadius='4' Background='{DynamicResource c.accent}'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
        </Track></Grid>
      <ControlTemplate.Triggers><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger></ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='TextBox'>
    <Setter Property='Foreground' Value='{DynamicResource c.text}'/>
    <Setter Property='Background' Value='{DynamicResource c.field}'/>
    <Setter Property='BorderBrush' Value='{DynamicResource c.border}'/>
    <Setter Property='CaretBrush' Value='{DynamicResource c.text}'/>
    <Setter Property='SelectionBrush' Value='{DynamicResource c.accent}'/>
    <Setter Property='Padding' Value='6,0'/>
    <Setter Property='Height' Value='28'/>
    <Setter Property='VerticalContentAlignment' Value='Center'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'>
      <Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='5'>
        <ScrollViewer x:Name='PART_ContentHost' VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/></Border>
      <ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource c.accent}'/></Trigger></ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='ComboBoxItem'>
    <Setter Property='Foreground' Value='{DynamicResource c.text}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBoxItem'>
      <Border x:Name='b' Padding='10,5' Background='Transparent'><ContentPresenter/></Border>
      <ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource c.hover}'/></Trigger></ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='ComboBox'>
    <Setter Property='Foreground' Value='{DynamicResource c.text}'/>
    <Setter Property='Height' Value='28'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBox'>
      <Grid>
        <ToggleButton Focusable='False' ClickMode='Press' IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'>
          <ToggleButton.Template><ControlTemplate TargetType='ToggleButton'>
            <Border Background='{DynamicResource c.field}' BorderBrush='{DynamicResource c.border}' BorderThickness='1' CornerRadius='5'>
              <Path HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,10,0' Data='M0,0 L4,4 L8,0' Stroke='{DynamicResource c.muted}' StrokeThickness='1.5'/></Border>
          </ControlTemplate></ToggleButton.Template></ToggleButton>
        <ContentPresenter IsHitTestVisible='False' Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}' Margin='10,0,26,0' VerticalAlignment='Center'/>
        <Popup x:Name='PART_Popup' IsOpen='{TemplateBinding IsDropDownOpen}' AllowsTransparency='True' Placement='Bottom' Focusable='False'>
          <Border Margin='0,2,8,8' Background='{DynamicResource c.panel}' BorderBrush='{DynamicResource c.border}' BorderThickness='1' CornerRadius='6' Padding='0,4' MinWidth='{TemplateBinding ActualWidth}' MaxHeight='{TemplateBinding MaxDropDownHeight}'>
            <ScrollViewer><ItemsPresenter/></ScrollViewer></Border></Popup>
      </Grid></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Thumb' TargetType='Thumb'>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Thumb'>
      <Border x:Name='b' Margin='2' CornerRadius='3' Background='{DynamicResource c.thumb}'/>
      <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource c.thumbHover}'/></Trigger></ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Page' TargetType='RepeatButton'><Setter Property='Focusable' Value='False'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></Setter.Value></Setter></Style>
  <Style TargetType='ScrollBar'>
    <Setter Property='Width' Value='11'/><Setter Property='MinWidth' Value='11'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
      <Track x:Name='PART_Track' IsDirectionReversed='True'>
        <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Style='{StaticResource Page}'/></Track.DecreaseRepeatButton>
        <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Style='{StaticResource Page}'/></Track.IncreaseRepeatButton>
        <Track.Thumb><Thumb Style='{StaticResource Thumb}' MinHeight='24'/></Track.Thumb></Track>
    </ControlTemplate></Setter.Value></Setter>
    <Style.Triggers><Trigger Property='Orientation' Value='Horizontal'>
      <Setter Property='Width' Value='Auto'/><Setter Property='MinWidth' Value='0'/><Setter Property='Height' Value='11'/><Setter Property='MinHeight' Value='11'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
        <Track x:Name='PART_Track'>
          <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageLeftCommand' Style='{StaticResource Page}'/></Track.DecreaseRepeatButton>
          <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageRightCommand' Style='{StaticResource Page}'/></Track.IncreaseRepeatButton>
          <Track.Thumb><Thumb Style='{StaticResource Thumb}' MinWidth='24'/></Track.Thumb></Track>
      </ControlTemplate></Setter.Value></Setter></Trigger></Style.Triggers>
  </Style>
  <Style TargetType='ToolTip'>
    <Setter Property='Foreground' Value='{DynamicResource c.text}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ToolTip'>
      <Border Background='{DynamicResource c.panel}' BorderBrush='{DynamicResource c.border}' BorderThickness='1' CornerRadius='5' Padding='8,4'><ContentPresenter/></Border>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='ContextMenu'>
    <Setter Property='Foreground' Value='{DynamicResource c.text}'/>
    <Setter Property='FontSize' Value='12.5'/>
    <Setter Property='HasDropShadow' Value='False'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ContextMenu'>
      <Border Background='{DynamicResource c.panel}' BorderBrush='{DynamicResource c.border}' BorderThickness='1' CornerRadius='8' Padding='4'>
        <ScrollViewer VerticalScrollBarVisibility='Auto' MaxHeight='760'><StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/></ScrollViewer></Border>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='{x:Static MenuItem.SeparatorStyleKey}' TargetType='Separator'>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Separator'><Border Height='1' Margin='8,4' Background='{DynamicResource c.border}'/></ControlTemplate></Setter.Value></Setter>
  </Style>
  <ControlTemplate x:Key='MenuTop' TargetType='MenuItem'>
    <Border x:Name='b' Background='Transparent' CornerRadius='5' Padding='9,4'>
      <Grid><ContentPresenter ContentSource='Header' RecognizesAccessKey='True'/>
        <Popup x:Name='PART_Popup' IsOpen='{Binding IsSubmenuOpen, RelativeSource={RelativeSource TemplatedParent}}' AllowsTransparency='True' Placement='Bottom' Focusable='False' VerticalOffset='5' HorizontalOffset='-9'>
          <Border Background='{DynamicResource c.panel}' BorderBrush='{DynamicResource c.border}' BorderThickness='1' CornerRadius='8' Padding='4'>
            <ScrollViewer VerticalScrollBarVisibility='Auto' MaxHeight='760'><StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/></ScrollViewer></Border></Popup></Grid></Border>
    <ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource c.hover}'/></Trigger></ControlTemplate.Triggers>
  </ControlTemplate>
  <Style TargetType='MenuItem'>
    <Setter Property='Foreground' Value='{DynamicResource c.text}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='MenuItem'>
      <Border x:Name='b' Background='Transparent' CornerRadius='5' Padding='0,5,8,5' MinWidth='170'>
        <Grid><Grid.ColumnDefinitions><ColumnDefinition Width='32'/><ColumnDefinition/><ColumnDefinition Width='Auto'/><ColumnDefinition Width='14'/></Grid.ColumnDefinitions>
          <ContentPresenter x:Name='i' ContentSource='Icon' HorizontalAlignment='Center' VerticalAlignment='Center'/>
          <Path x:Name='c' Visibility='Collapsed' Data='M0,4 L3.4,7.4 L9.4,1' Stroke='{DynamicResource c.accent}' StrokeThickness='2' HorizontalAlignment='Center' VerticalAlignment='Center'/>
          <ContentPresenter Grid.Column='1' ContentSource='Header' RecognizesAccessKey='True' VerticalAlignment='Center'/>
          <TextBlock Grid.Column='2' Text='{TemplateBinding InputGestureText}' Foreground='{DynamicResource c.muted}' Margin='28,0,4,0' FontSize='11.5' VerticalAlignment='Center'/>
          <Path x:Name='a' Grid.Column='3' Visibility='Collapsed' Data='M0,0 L4,4 L0,8' Stroke='{DynamicResource c.muted}' StrokeThickness='1.4' HorizontalAlignment='Right' VerticalAlignment='Center'/>
          <Popup x:Name='PART_Popup' IsOpen='{Binding IsSubmenuOpen, RelativeSource={RelativeSource TemplatedParent}}' AllowsTransparency='True' Placement='Right' Focusable='False' HorizontalOffset='6' VerticalOffset='-10'>
            <Border Background='{DynamicResource c.panel}' BorderBrush='{DynamicResource c.border}' BorderThickness='1' CornerRadius='8' Padding='4'>
              <ScrollViewer VerticalScrollBarVisibility='Auto' MaxHeight='700'><StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/></ScrollViewer></Border></Popup>
        </Grid></Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource c.hover}'/></Trigger>
        <Trigger Property='IsChecked' Value='True'><Setter TargetName='c' Property='Visibility' Value='Visible'/><Setter TargetName='i' Property='Visibility' Value='Collapsed'/></Trigger>
        <Trigger Property='HasItems' Value='True'><Setter TargetName='a' Property='Visibility' Value='Visible'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.4'/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
    <Style.Triggers>
      <Trigger Property='Role' Value='TopLevelHeader'><Setter Property='Template' Value='{StaticResource MenuTop}'/></Trigger>
    </Style.Triggers>
  </Style>
  <Style TargetType='ListBox'>
    <Setter Property='Foreground' Value='{DynamicResource c.text}'/>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='BorderThickness' Value='0'/>
    <Setter Property='ScrollViewer.HorizontalScrollBarVisibility' Value='Disabled'/>
    <Setter Property='VirtualizingStackPanel.IsVirtualizing' Value='True'/>
    <Setter Property='VirtualizingStackPanel.VirtualizationMode' Value='Recycling'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
  </Style>
  <Style TargetType='ListBoxItem'>
    <Setter Property='Foreground' Value='{DynamicResource c.text}'/>
    <Setter Property='HorizontalContentAlignment' Value='Stretch'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'>
      <Border x:Name='b' Padding='8,3' Background='Transparent'><ContentPresenter/></Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource c.hover}'/></Trigger>
        <Trigger Property='IsSelected' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource c.selected}'/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='TreeView'>
    <Setter Property='Background' Value='Transparent'/><Setter Property='BorderThickness' Value='0'/>
    <Setter Property='Foreground' Value='{DynamicResource c.text}'/>
    <Setter Property='ScrollViewer.HorizontalScrollBarVisibility' Value='Disabled'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
  </Style>
  <Style TargetType='TreeViewItem'>
    <Setter Property='Foreground' Value='{DynamicResource c.text}'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TreeViewItem'>
      <StackPanel>
        <Border x:Name='b' Background='Transparent' Height='25'>
          <DockPanel Margin='{TemplateBinding Padding}'>
            <ToggleButton x:Name='e' Width='18' Focusable='False' IsChecked='{Binding IsExpanded, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'>
              <ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border Background='Transparent'>
                <Path x:Name='p' Data='M0,0 L4,4 L0,8' Stroke='{DynamicResource c.muted}' StrokeThickness='1.4' HorizontalAlignment='Center' VerticalAlignment='Center' RenderTransformOrigin='0.5,0.5'/></Border>
                <ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'><Setter TargetName='p' Property='RenderTransform'><Setter.Value><RotateTransform Angle='90'/></Setter.Value></Setter></Trigger></ControlTemplate.Triggers>
              </ControlTemplate></ToggleButton.Template></ToggleButton>
            <ContentPresenter x:Name='PART_Header' ContentSource='Header' VerticalAlignment='Center'/></DockPanel></Border>
        <ItemsPresenter x:Name='h'/></StackPanel>
      <ControlTemplate.Triggers>
        <Trigger Property='IsExpanded' Value='False'><Setter TargetName='h' Property='Visibility' Value='Collapsed'/></Trigger>
        <Trigger Property='HasItems' Value='False'><Setter TargetName='e' Property='Visibility' Value='Hidden'/></Trigger>
        <Trigger SourceName='b' Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource c.hover}'/></Trigger>
        <Trigger Property='IsSelected' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource c.selected}'/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Tool' TargetType='Button' BasedOn='{StaticResource Plain}'>
    <Setter Property='Background' Value='{DynamicResource c.field}'/>
  </Style>
  <Style TargetType='PasswordBox'>
    <Setter Property='Foreground' Value='{DynamicResource c.text}'/>
    <Setter Property='CaretBrush' Value='{DynamicResource c.text}'/>
    <Setter Property='SelectionBrush' Value='{DynamicResource c.accent}'/>
    <Setter Property='Height' Value='28'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='PasswordBox'>
      <Border x:Name='b' Background='{DynamicResource c.field}' BorderBrush='{DynamicResource c.border}' BorderThickness='1' CornerRadius='5'>
        <ScrollViewer x:Name='PART_ContentHost' Margin='6,0' VerticalAlignment='Center'/></Border>
      <ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource c.accent}'/></Trigger></ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='ListView' BasedOn='{StaticResource {x:Type ListBox}}'>
    <Setter Property='ScrollViewer.HorizontalScrollBarVisibility' Value='Disabled'/>
  </Style>
  <Style x:Key='Rows' TargetType='ListViewItem'>
    <Setter Property='HorizontalContentAlignment' Value='Stretch'/>
    <Setter Property='Foreground' Value='{DynamicResource c.text}'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Height' Value='31'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListViewItem'>
      <Border x:Name='b' Background='Transparent' BorderBrush='Transparent' BorderThickness='0,1' Padding='2,0,0,0'><GridViewRowPresenter VerticalAlignment='Center'/></Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource c.hover}'/></Trigger>
        <Trigger Property='IsSelected' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource c.selected}'/></Trigger>
        <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource c.border}'/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='GridViewColumnHeader'>
    <Setter Property='Foreground' Value='{DynamicResource c.muted}'/>
    <Setter Property='FontWeight' Value='SemiBold'/>
    <Setter Property='FontSize' Value='12'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='GridViewColumnHeader'>
      <Grid><Border x:Name='b' Background='Transparent' BorderBrush='{DynamicResource c.border}' BorderThickness='0,0,0,1' Padding='6,0,8,0' Height='32'><ContentPresenter VerticalAlignment='Center' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'/></Border>
        <Thumb x:Name='PART_HeaderGripper' HorizontalAlignment='Right' Width='9' Cursor='SizeWE'><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='Transparent'><Border Width='1' Height='14' HorizontalAlignment='Right' Background='{DynamicResource c.border}'/></Border></ControlTemplate></Thumb.Template></Thumb></Grid>
      <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource c.hover}'/></Trigger>
        <Trigger Property='Role' Value='Padding'><Setter TargetName='PART_HeaderGripper' Property='Visibility' Value='Collapsed'/></Trigger></ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <DataTemplate x:Key='cell.name'><DockPanel Margin='0'>
    <TextBlock Text='{Binding Glyph}' Foreground='{Binding GlyphBrush}' FontFamily='pack://application:,,,/fonts/#Font Awesome 6 Free Solid' FontSize='15' Width='26' TextAlignment='Left' VerticalAlignment='Center'/>
    <TextBlock DockPanel.Dock='Right' Text='{Binding Lock}' Foreground='{DynamicResource c.muted}' FontFamily='pack://application:,,,/fonts/#Font Awesome 6 Free Solid' FontSize='10' Margin='6,0,0,0' VerticalAlignment='Center'/>
    <TextBlock TextTrimming='CharacterEllipsis' VerticalAlignment='Center' ToolTip='{Binding Name}'><Run Text='{Binding Name, Mode=OneWay}'/><Run Text='{Binding Where, Mode=OneWay}' Foreground='{DynamicResource c.muted}'/></TextBlock></DockPanel></DataTemplate>
  <DataTemplate x:Key='cell.size'><TextBlock Text='{Binding SizeText}' TextAlignment='Right'/></DataTemplate>
  <DataTemplate x:Key='cell.packed'><TextBlock Text='{Binding PackedText}' TextAlignment='Right'/></DataTemplate>
  <DataTemplate x:Key='cell.ratio'><StackPanel Orientation='Horizontal' Visibility='{Binding RatioShown}'>
    <Border Width='58' Height='5' CornerRadius='2.5' Background='{DynamicResource c.track}' VerticalAlignment='Center'><Border Width='{Binding RatioWidth}' HorizontalAlignment='Left' CornerRadius='2.5' Background='{DynamicResource c.accent}'/></Border>
    <TextBlock Text='{Binding RatioText}' Foreground='{DynamicResource c.muted}' FontSize='11.5' Margin='8,0,0,0' VerticalAlignment='Center'/></StackPanel></DataTemplate>
  <DataTemplate x:Key='cell.date'><TextBlock Text='{Binding DateText}' TextTrimming='CharacterEllipsis'/></DataTemplate>
  <DataTemplate x:Key='cell.type'><TextBlock Text='{Binding TypeText}' TextTrimming='CharacterEllipsis'/></DataTemplate>
</ResourceDictionary>";
    }
}
