using System.Windows;

// WPF 自定义控件（KxIconButton / KxToolGroup）的默认样式放在 Themes/Generic.xaml，
// 必须通过程序集级 ThemeInfo 告诉 WPF 去本程序集的主题字典里找；
// 缺这一行时 DefaultStyleKey 找不到样式，控件会"存在但不可见"（Sinan 2026-11-30 实测）。
[assembly: ThemeInfo(
    ResourceDictionaryLocation.None,
    ResourceDictionaryLocation.SourceAssembly)]
