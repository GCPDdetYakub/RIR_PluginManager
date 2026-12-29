using System;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;

namespace RIR_PluginManager
{
    /// Визуальный стиль окна (YakUI, «макет G»): тёплый светлый фон, один оранжевый акцент,
    /// моноширинные подписи ЗАГЛАВНЫМИ, тонкие линии 1 px, скругления 8 / 6 / 12, без градиентов и эмодзи.
    internal static class Theme
    {
        static Color C(uint rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        static SolidColorBrush S(uint rgb) { var b = new SolidColorBrush(C(rgb)); b.Freeze(); return b; }

        // ---------- Токены ----------
        public static readonly Brush Bg = S(0xF4F3F0);          // фон окна
        public static readonly Brush Surface = S(0xFFFFFF);     // карточки, поля ввода, всплывающие окна
        public static readonly Brush Surface2 = S(0xE7E5E0);    // подложка сегментных переключателей
        public static readonly Brush Line = S(0xDAD8D2);        // рамки и разделители
        public static readonly Brush LineSoft = S(0xECEAE5);    // линии внутри таблицы
        public static readonly Brush LineStrong = S(0x1C1C1C);  // линии над/под блоком цифр в карточке
        public static readonly Brush Tick = S(0xC9C6BF);        // штрихи полосы прокрутки
        public static readonly Brush Text = S(0x1C1C1C);
        public static readonly Brush Text2 = S(0x55544F);
        public static readonly Brush Accent = S(0xFF5B14);
        public static readonly Brush AccentHover = S(0xFF7033);
        public static readonly Brush OnAccent = S(0x111111);    // текст на акценте
        public static readonly Brush Hover = S(0xF4F3F0);       // подсветка строки/кнопки при наведении
        public static readonly Brush Selected = S(0xF4F3F0);    // фон выбранной строки

        public static readonly Brush Error = S(0xC4162A);       // ✖ не загрузится
        public static readonly Brush Warning = S(0xC77700);     // ⚠ возможны проблемы
        public static readonly Brush Info = S(0xA6A39A);        // ℹ к сведению; также рамка пустого флажка и серый текст подстрок
        public static readonly Brush Ok = S(0x2E9E6B);          // ✔ замечаний нет
        public static readonly Brush Rust = S(0xA9500F);        // предупреждения: текст без фона и рамки

        public static readonly Brush Muted = Info;              // недоступный / второстепенный текст

        public static readonly Color ShadowColor = Color.FromArgb(0x24, 0, 0, 0);

        // ---------- Шрифты ----------
        // Inter и IBM Plex Mono (SIL OFL) встроены в сборку как ресурсы (папка Fonts);
        // если шрифт не загрузился, WPF берёт следующий в списке: Segoe UI / Consolas.
        public static readonly FontFamily Sans = MakeFamily("./Fonts/#Inter, Segoe UI", "Segoe UI");
        public static readonly FontFamily Mono = MakeFamily("./Fonts/#IBM Plex Mono, Consolas", "Consolas");

        static FontFamily MakeFamily(string spec, string fallback)
        {
            try
            {
                EnsurePackScheme();
                var baseUri = new Uri("pack://application:,,,/" + typeof(Theme).Assembly.GetName().Name + ";component/");
                return new FontFamily(baseUri, spec);
            }
            catch (Exception ex)
            {
                PluginStore.Log(L.T("Шрифты окна не загружены, используются системные: ", "Window fonts not loaded, system fonts are used: ") + ex.Message);
                return new FontFamily(fallback);
            }
        }

        /// Схема pack:// регистрируется WPF при первом обращении к PackUriHelper/Application;
        /// в чужом процессе (Revit) делаем это явно.
        static void EnsurePackScheme()
        {
            if (UriParser.IsKnownScheme("pack")) return;
            try { var _ = System.IO.Packaging.PackUriHelper.UriSchemePack; } catch { }
            if (!UriParser.IsKnownScheme("pack"))
                UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);
        }

        // ---------- Размеры ----------
        public const double RadiusControl = 8;     // поля, кнопки, списки, сегменты
        public const double RadiusInner = 6;       // кнопки внутри сегментного переключателя и внутри блоков
        public const double RadiusCard = 12;       // карточки и всплывающие окна
        public const int TooltipDelay = 200;       // подсказки при наведении, мс (дизайн-код, раздел 5)

        public static string Glyph(IssueLevel? level) => level switch
        {
            IssueLevel.Error => "✖",
            IssueLevel.Warning => "⚠",
            IssueLevel.Info => "ℹ",
            _ => "✔"
        };

        public static Brush LevelBrush(IssueLevel? level) => level switch
        {
            IssueLevel.Error => Error,
            IssueLevel.Warning => Warning,
            IssueLevel.Info => Info,
            _ => Ok
        };

        public static ResourceDictionary Load() => (ResourceDictionary)XamlReader.Parse(Xaml);

        // Стили общих элементов: тонкая полоса прокрутки (карточка, настройки), подсказка, поле ввода.
        const string Xaml = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>

  <Style x:Key='ThinThumb' TargetType='Thumb'>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Thumb'>
          <Border CornerRadius='3' Background='#C9C6BF'/>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key='PageButton' TargetType='RepeatButton'>
    <Setter Property='Focusable' Value='False'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='RepeatButton'>
          <Border Background='Transparent'/>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType='ScrollBar'>
    <Setter Property='Width' Value='6'/>
    <Setter Property='MinWidth' Value='6'/>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ScrollBar'>
          <Track x:Name='PART_Track' IsDirectionReversed='True'>
            <Track.DecreaseRepeatButton><RepeatButton Style='{StaticResource PageButton}' Command='ScrollBar.PageUpCommand'/></Track.DecreaseRepeatButton>
            <Track.IncreaseRepeatButton><RepeatButton Style='{StaticResource PageButton}' Command='ScrollBar.PageDownCommand'/></Track.IncreaseRepeatButton>
            <Track.Thumb><Thumb Style='{StaticResource ThinThumb}'/></Track.Thumb>
          </Track>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
    <Style.Triggers>
      <Trigger Property='Orientation' Value='Horizontal'>
        <Setter Property='Width' Value='Auto'/>
        <Setter Property='Height' Value='6'/>
        <Setter Property='MinHeight' Value='6'/>
        <Setter Property='Template'>
          <Setter.Value>
            <ControlTemplate TargetType='ScrollBar'>
              <Track x:Name='PART_Track'>
                <Track.DecreaseRepeatButton><RepeatButton Style='{StaticResource PageButton}' Command='ScrollBar.PageLeftCommand'/></Track.DecreaseRepeatButton>
                <Track.IncreaseRepeatButton><RepeatButton Style='{StaticResource PageButton}' Command='ScrollBar.PageRightCommand'/></Track.IncreaseRepeatButton>
                <Track.Thumb><Thumb Style='{StaticResource ThinThumb}'/></Track.Thumb>
              </Track>
            </ControlTemplate>
          </Setter.Value>
        </Setter>
      </Trigger>
    </Style.Triggers>
  </Style>

  <Style TargetType='ToolTip'>
    <Setter Property='Background' Value='#1C1C1C'/>
    <Setter Property='Foreground' Value='#FFFFFF'/>
    <Setter Property='BorderThickness' Value='0'/>
    <Setter Property='Padding' Value='8,5'/>
    <Setter Property='FontSize' Value='12'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ToolTip'>
          <Border Background='{TemplateBinding Background}' CornerRadius='6' Padding='{TemplateBinding Padding}' MaxWidth='420'>
            <ContentPresenter>
              <ContentPresenter.Resources>
                <Style TargetType='TextBlock'><Setter Property='TextWrapping' Value='Wrap'/></Style>
              </ContentPresenter.Resources>
            </ContentPresenter>
          </Border>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key='BareTextBox' TargetType='TextBox'>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='BorderThickness' Value='0'/>
    <Setter Property='Padding' Value='0'/>
    <Setter Property='Foreground' Value='#1C1C1C'/>
    <Setter Property='CaretBrush' Value='#1C1C1C'/>
    <Setter Property='SelectionBrush' Value='#FF5B14'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='TextBox'>
          <ScrollViewer x:Name='PART_ContentHost' Background='{TemplateBinding Background}' Focusable='False'
                        HorizontalScrollBarVisibility='Hidden' VerticalScrollBarVisibility='Hidden'/>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
</ResourceDictionary>";
    }
}
