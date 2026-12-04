using System.Collections.ObjectModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Gungun.Services;
using Gungun.Settings;
using Windows.UI;

using Gungun.Localization;
namespace Gungun.ViewModels;

/// <summary>Which of the three theme options the settings page is on.</summary>
public enum AppThemeMode
{
    System,
    Light,
    Dark,
}

/// <summary>One colour dot in the accent picker; keeps its own selected state for the tick.</summary>
public sealed class AccentSwatch : ObservableObject
{
    private bool _isSelected;

    public AccentSwatch(string id, Color color, string? customHex = null)
    {
        Id = id;
        Color = color;
        Brush = new SolidColorBrush(color);
        CheckBrush = new SolidColorBrush(AppearanceAccents.InkOn(id, customHex).ToColor());
        Name = AppearanceService.AccentName(id, customHex);
        IsCustom = AppearanceIds.IsCustomAccent(id);
    }

    /// <summary>True for the swatch that follows the user's own colour rather than a fixed one.</summary>
    public bool IsCustom { get; }

    public string Id { get; }

    public string Name { get; }

    public Color Color { get; }

    public SolidColorBrush Brush { get; }

    /// <summary>
    /// The tick colour for the selected swatch. White is only legible on the dark accents; Sky,
    /// Green and Orange need the near-black ink instead.
    /// </summary>
    public SolidColorBrush CheckBrush { get; }

    public Visibility CheckVisibility => _isSelected ? Visibility.Visible : Visibility.Collapsed;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value))
            {
                OnPropertyChanged(nameof(CheckVisibility));
            }
        }
    }
}

/// <summary>
/// The settings pages' shared state. Every setter writes through to settings.json and then asks
/// <see cref="AppearanceService"/> to apply the result, so the notch behind the window repaints
/// while the slider is still moving.
/// </summary>
/// <remarks>
/// Persistence is the workspace's settings.json rather than
/// <c>ApplicationData.Current.LocalSettings</c>: Gungun ships unpackaged (WindowsPackageType None),
/// and the Windows settings container is only available to packaged apps - it throws on identity
/// -less builds. settings.json lives in %LOCALAPPDATA%\Gungun and is written atomically.
/// </remarks>
public sealed class AppearanceSettingsViewModel : ObservableObject
{
    private readonly WorkspaceSettings _settings;
    private readonly Action _save;
    private readonly SolidColorBrush _previewBrush;

    public AppearanceSettingsViewModel(WorkspaceSettings settings, Action save)
    {
        _settings = settings;
        _save = save;

        foreach (var id in AppearanceService.AccentOrder)
        {
            Accents.Add(new AccentSwatch(id, AppearanceService.AccentColor(id)));
        }

        // The custom swatch is always last, and wears the user's colour when there is one.
        Accents.Add(new AccentSwatch(
            AppearanceIds.Custom,
            AppearanceAccents.Resolve(AppearanceIds.Custom, settings.AccentCustom).ToColor(),
            settings.AccentCustom));

        _previewBrush = new SolidColorBrush(AppearanceService.TintColor(settings));
        SyncAccents();
    }

    public ObservableCollection<AccentSwatch> Accents { get; } = new();

    /// <summary>The accent's id: ink, sage, lavender, mustard, steel or red.</summary>
    public string Accent
    {
        get => _settings.Accent;
        set
        {
            var next = AppearanceIds.NormalizeAccent(value);
            if (string.Equals(_settings.Accent, next, StringComparison.Ordinal))
            {
                return;
            }

            _settings.Accent = next;
            Commit(nameof(Accent));
            SyncAccents();
            OnPropertyChanged(nameof(AccentInk));
        }
    }

    /// <summary>
    /// The ink the live preview pill's label draws with. It follows the swatch rather than sitting
    /// at white: Sky, Green and Orange are far too light to carry a white label.
    /// </summary>
    public SolidColorBrush AccentInk =>
        new(AppearanceAccents.InkOn(_settings.Accent, _settings.AccentCustom).ToColor());

    /// <summary>The user's own accent, as the picker's colour rather than as a string.</summary>
    public Color CustomAccentColor =>
        AppearanceAccents.Resolve(AppearanceIds.Custom, _settings.AccentCustom).ToColor();

    /// <summary>
    /// Stores a colour picked by the user and switches the accent to it. The swatch follows at once;
    /// the glass follows through <see cref="Commit"/> like every other appearance setting.
    /// </summary>
    public void SetCustomAccent(Color color)
    {
        var hex = AppearanceAccents.ToHex(new ThemeColor(color.R, color.G, color.B, 0xFF));

        if (string.Equals(_settings.AccentCustom, hex, StringComparison.OrdinalIgnoreCase)
            && AppearanceIds.IsCustomAccent(_settings.Accent))
        {
            return;
        }

        _settings.AccentCustom = hex;
        _settings.Accent = AppearanceIds.Custom;
        Commit(nameof(Accent));
        SyncAccents();
        OnPropertyChanged(nameof(CustomAccentColor));
        OnPropertyChanged(nameof(AccentInk));
    }

    /// <summary>0 is fully tinted, 90 is the clearest the slider goes.</summary>
    public double GlassOpacity
    {
        get => _settings.GlassClarity;
        set
        {
            var next = Math.Clamp((int)Math.Round(value), 0, AppearanceService.MaxClarity);
            if (_settings.GlassClarity == next)
            {
                return;
            }

            _settings.GlassClarity = next;
            Commit(nameof(GlassOpacity));
        }
    }

    /// <summary>The slider's top, so the page and the clamp cannot disagree about where clear ends.</summary>
    public double MaxGlassOpacity => AppearanceService.MaxClarity;

    /// <summary>
    /// The desktop picture the preview is composited over, or null when there is none. Loaded once:
    /// the wallpaper does not change while the page is open, and decoding it per slider tick would
    /// make the slider feel broken.
    /// </summary>
    public ImageSource? WallpaperImage => Wallpaper.TryLoad();

    /// <summary>
    /// The wallpaper cropped the way the shell actually meets it: the notch hangs on the top edge,
    /// so the pixels behind it are the top of the picture, not its middle. A stretched whole image
    /// would show a part of the desktop the shell never covers - usually the busiest part.
    /// </summary>
    public Brush? WallpaperBrush => Wallpaper.TryLoad() is { } image
        ? new ImageBrush
        {
            ImageSource = image,
            Stretch = Stretch.UniformToFill,
            AlignmentX = AlignmentX.Center,
            AlignmentY = AlignmentY.Top,
        }
        : null;

    /// <summary>Whether the preview is showing a real desktop rather than a plain rectangle.</summary>
    public bool HasWallpaper => Wallpaper.TryLoad() is not null;

    /// <summary>What the preview is standing on, said plainly so the picture is not mistaken for a mock.</summary>
    public string WallpaperCaption => HasWallpaper
        ? Loc.T("appearancepage.preview-wallpaper", "Previewed over your desktop wallpaper")
        : Loc.T("appearancepage.preview-plain", "No wallpaper picture found - the preview uses a plain backdrop");

    /// <summary>The same, for the card fill.</summary>
    public string CardClarityHint => ShellCopy.CardClarityHint(_settings);

    public bool ShowGlassOutlines
    {
        get => _settings.GlassOutlines;
        set
        {
            if (_settings.GlassOutlines == value)
            {
                return;
            }

            _settings.GlassOutlines = value;
            Commit(nameof(ShowGlassOutlines));
        }
    }

    /// <summary>Whether the cards may show the desktop through them, in every tab.</summary>
    public bool CardGlass
    {
        get => _settings.CardGlass;
        set
        {
            if (_settings.CardGlass == value)
            {
                return;
            }

            _settings.CardGlass = value;
            Commit(nameof(CardGlass));
            OnPropertyChanged(nameof(CardClarityHint));
        }
    }

    /// <summary>0 is solid, 100 is as clear as the card fill allows.</summary>
    public double CardTransparency
    {
        get => _settings.CardClarity;
        set
        {
            var next = Math.Clamp((int)Math.Round(value), 0, 100);
            if (_settings.CardClarity == next)
            {
                return;
            }

            _settings.CardClarity = next;
            Commit(nameof(CardTransparency));
        }
    }

    /// <summary>glass, solid or minimal.</summary>
    public string AppStyle
    {
        get => _settings.AppStyle;
        set
        {
            var next = AppearanceIds.NormalizeStyle(value);
            if (string.Equals(_settings.AppStyle, next, StringComparison.Ordinal))
            {
                return;
            }

            _settings.AppStyle = next;

            // Picking the glass style is a request to see the material, so never leave it on the
            // opaque end of the slider: half way shows the desktop without washing out the text.
            if (string.Equals(next, AppearanceIds.Glass, StringComparison.Ordinal) && _settings.GlassClarity == 0)
            {
                _settings.GlassClarity = 55;
                OnPropertyChanged(nameof(GlassOpacity));
            }

            Commit(nameof(AppStyle));
            OnPropertyChanged(nameof(ShowGlassOutlines));
            OnPropertyChanged(nameof(CardClarityHint));
        }
    }

    /// <summary>notch, windowed or floating.</summary>
    public string WindowMode
    {
        get => _settings.WindowMode;
        set
        {
            var next = AppearanceIds.NormalizeWindowMode(value);
            if (string.Equals(_settings.WindowMode, next, StringComparison.Ordinal))
            {
                return;
            }

            _settings.WindowMode = next;
            _save();
            OnPropertyChanged(nameof(WindowMode));
        }
    }

    public AppThemeMode CurrentTheme
    {
        get => _settings.AppTheme switch
        {
            AppearanceIds.Light => AppThemeMode.Light,
            AppearanceIds.Dark => AppThemeMode.Dark,
            _ => AppThemeMode.System,
        };
        set
        {
            var id = value switch
            {
                AppThemeMode.Light => AppearanceIds.Light,
                AppThemeMode.Dark => AppearanceIds.Dark,
                _ => AppearanceIds.System,
            };

            if (string.Equals(_settings.AppTheme, id, StringComparison.Ordinal))
            {
                return;
            }

            _settings.AppTheme = id;
            Commit(nameof(CurrentTheme));
        }
    }

    public bool UseSystemFont
    {
        get => _settings.UseSystemFont;
        set
        {
            if (_settings.UseSystemFont == value)
            {
                return;
            }

            _settings.UseSystemFont = value;
            Commit(nameof(UseSystemFont));
            OnPropertyChanged(nameof(FontStatus));
        }
    }

    public bool UseHeroAnimations
    {
        get => _settings.HeroAnimations;
        set
        {
            if (_settings.HeroAnimations == value)
            {
                return;
            }

            _settings.HeroAnimations = value;
            Commit(nameof(UseHeroAnimations));
        }
    }

    /// <summary>The imported face's file name, or an empty string before anything is imported.</summary>
    public string CustomFontLabel =>
        string.IsNullOrWhiteSpace(_settings.CustomFontPath)
            ? string.Empty
            : System.IO.Path.GetFileName(_settings.CustomFontPath);

    public Visibility CustomFontClearVisibility =>
        string.IsNullOrWhiteSpace(_settings.CustomFontPath) ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>
    /// The family the imported file calls itself, or null when it is missing or unreadable. Read
    /// from the file, never guessed from its name: XAML resolves a family, not a path.
    /// </summary>
    private string? CustomFontFamily => AppearanceService.ReadFontFamily(_settings.CustomFontPath);

    /// <summary>Says where the font stands, because a typeface can only be swapped at startup.</summary>
    public string FontStatus
    {
        get
        {
            if (string.IsNullOrWhiteSpace(_settings.CustomFontPath))
            {
                return Loc.T(
                    "appearancepage.font-in-use",
                    "No font imported. Gungun is using {font}.",
                    new { font = AppearanceService.SystemFontFamily });
            }

            var family = CustomFontFamily;
            if (family is null)
            {
                return $"{CustomFontLabel} is imported but its family name cannot be read, so {AppearanceService.SystemFontFamily} is in use.";
            }

            return _settings.UseSystemFont
                ? $"{family} is imported; the system font is in use."
                : $"{family} is imported and active after a restart.";
        }
    }

    /// <summary>The sample task behind the slider, painted with the shell tint as it stands now.</summary>
    public SolidColorBrush PreviewBrush => _previewBrush;

    /// <summary>Copies the chosen font beside the database and switches the app to it on next launch.</summary>
    public string ImportFont(string sourcePath)
    {
        // The family is read before anything is copied: importing a file XAML cannot name would
        // leave the settings page claiming a typeface the app silently replaced with Segoe UI.
        var family = AppearanceService.ReadFontFamily(sourcePath);
        if (family is null)
        {
            return Loc.T("appearancepage.font-unreadable", "That file is not a font Gungun can read.");
        }

        try
        {
            var folder = System.IO.Path.Combine(AppData.Root, "fonts");

            System.IO.Directory.CreateDirectory(folder);

            var copy = System.IO.Path.Combine(folder, System.IO.Path.GetFileName(sourcePath));
            System.IO.File.Copy(sourcePath, copy, overwrite: true);

            _settings.CustomFontPath = copy;
            _settings.UseSystemFont = false;
            _save();

            OnPropertyChanged(nameof(CustomFontLabel));
            OnPropertyChanged(nameof(CustomFontClearVisibility));
            OnPropertyChanged(nameof(UseSystemFont));
            OnPropertyChanged(nameof(FontStatus));

            // The family has to be registered before a window parses its styles, so the import is
            // honest about needing a restart instead of pretending the text changed.
            return Loc.T(
                "appearancepage.font-imported",
                "{font} imported. Restart Gungun to wear it.",
                new { font = family });
        }
        catch (Exception ex)
        {
            AppLogger.Log("The font could not be imported", ex);
            return Loc.T("appearancepage.font-copy-failed", "That file could not be copied.");
        }
    }

    public void ClearCustomFont()
    {
        _settings.CustomFontPath = string.Empty;
        _settings.UseSystemFont = true;
        _save();

        OnPropertyChanged(nameof(CustomFontLabel));
        OnPropertyChanged(nameof(CustomFontClearVisibility));
        OnPropertyChanged(nameof(UseSystemFont));
        OnPropertyChanged(nameof(FontStatus));
    }

    /// <summary>Saves, applies to the running app, and refreshes everything that mirrors a setting.</summary>
    private void Commit(string property)
    {
        _save();
        AppearanceService.Apply(_settings);

        _previewBrush.Color = AppearanceService.TintColor(_settings);
        OnPropertyChanged(property);
        OnPropertyChanged(nameof(PreviewBrush));
    }

    private void SyncAccents()
    {
        var custom = AppearanceAccents.Resolve(AppearanceIds.Custom, _settings.AccentCustom).ToColor();

        foreach (var swatch in Accents)
        {
            swatch.IsSelected = string.Equals(swatch.Id, _settings.Accent, StringComparison.OrdinalIgnoreCase);

            // The custom dot keeps wearing whatever colour is stored, tick or no tick.
            if (swatch.IsCustom)
            {
                swatch.Brush.Color = custom;
                swatch.CheckBrush.Color = AppearanceAccents.InkOn(AppearanceIds.Custom, _settings.AccentCustom).ToColor();
            }
        }
    }
}
