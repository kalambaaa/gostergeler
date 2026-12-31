using System.Windows;
using System.Windows.Markup;

namespace Gostergeler
{
    /// <summary>Right-click menu in the colours of the panel; the Windows default is glaring white.</summary>
    public static class DarkMenu
    {
        public static ResourceDictionary Load() { return (ResourceDictionary)XamlReader.Parse(Xaml); }

        const string Xaml = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style TargetType='ContextMenu'>
    <Setter Property='FontFamily' Value='Bahnschrift, Segoe UI'/><Setter Property='FontSize' Value='13'/>
    <Setter Property='Foreground' Value='#B9A880'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ContextMenu'>
      <Border Background='#121211' BorderBrush='#3A3428' BorderThickness='1' Padding='3'>
        <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>
      </Border></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='{x:Static MenuItem.SeparatorStyleKey}' TargetType='Separator'>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Separator'>
      <Border Height='1' Margin='8,4' Background='#2C2820'/></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='MenuItem'>
    <Setter Property='Foreground' Value='#B9A880'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='MenuItem'>
      <Border x:Name='Bg' Background='Transparent' Padding='8,6'>
        <Grid>
          <Grid.ColumnDefinitions><ColumnDefinition Width='20'/><ColumnDefinition/><ColumnDefinition Width='24'/></Grid.ColumnDefinitions>
          <Ellipse x:Name='Mark' Width='7' Height='7' Fill='#F0B030' HorizontalAlignment='Left' VerticalAlignment='Center' Margin='3,0,0,0' Visibility='Hidden'/>
          <ContentPresenter Grid.Column='1' ContentSource='Header' VerticalAlignment='Center'/>
          <Path x:Name='Arrow' Grid.Column='2' Data='M0,0 L4,4 0,8 Z' Fill='#B9A880' HorizontalAlignment='Right' VerticalAlignment='Center' Visibility='Hidden'/>
          <Popup x:Name='PART_Popup' Placement='Right' VerticalOffset='-9' HorizontalOffset='6' Focusable='False' AllowsTransparency='False'
                 IsOpen='{Binding IsSubmenuOpen, RelativeSource={RelativeSource TemplatedParent}}'>
            <Border Background='#121211' BorderBrush='#3A3428' BorderThickness='1' Padding='3'>
              <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>
            </Border>
          </Popup>
        </Grid>
      </Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsChecked' Value='True'><Setter TargetName='Mark' Property='Visibility' Value='Visible'/></Trigger>
        <Trigger Property='HasItems' Value='True'><Setter TargetName='Arrow' Property='Visibility' Value='Visible'/></Trigger>
        <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='Bg' Property='Background' Value='#33280F'/><Setter Property='Foreground' Value='#FFD062'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
</ResourceDictionary>";
    }
}
