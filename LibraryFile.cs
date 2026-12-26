using System.IO;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace KeyCase;

internal sealed record Shortcut(string Name, string Target, string Arguments = "", string WorkingDirectory = "",
    string Description = "", bool AsAdministrator = false, int WindowStyle = 0, string Group = "",
    string IconFile = "", int IconIndex = 0, int LegacyPlacement = 0, string LegacyWindowTitle = "",
    string LegacyProcessName = "", string LegacyRectangle = "", string RelativeTo = "");

internal sealed record Page(string Name, Dictionary<int, Shortcut> Shortcuts);

internal sealed record Preferences(bool StayOnTop = false, bool HideAfterLaunch = false, string Hotkey = HotkeyChord.Default,
    bool SilentUpdates = false, bool MinimizeOnClose = true, bool ShowFavorites = true);

internal sealed record MenuBackup(DateTimeOffset Created, string DeletedPage, List<Page> Pages,
    Dictionary<int, Shortcut> Favorites, string? MenuPath);

internal sealed record Library(List<Page> Pages, Dictionary<int, Shortcut> Favorites, Preferences Preferences,
    string? MenuPath = null, bool MenuDirty = false, List<MenuBackup>? DeleteHistory = null)
{
    public static Library Empty() => new([new Page("常用", [])], [], new Preferences());
}

internal static class LibraryFile
{
    internal const string MenuExtension = ".keycase";
    private const int MenuVersion = 1;
    private sealed record MenuDocument(int FormatVersion, List<Page> Pages, Dictionary<int, Shortcut> Favorites);
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    internal static readonly int[] Slots = [.. Enumerable.Range(16, 10), .. Enumerable.Range(30, 10), .. Enumerable.Range(44, 10)];
    internal static readonly int[] Favorites = [.. Enumerable.Range(59, 10)];

    public static string Location => LocationFor(Environment.ProcessPath!);

    internal static string LocationFor(string executable)
    {
        var appFolder = Path.GetDirectoryName(executable)!;
        if (File.Exists(Path.Combine(appFolder, "portable.flag")))
            return Path.Combine(appFolder, "shortcuts.json");

        if (string.Equals(Path.GetFileName(executable), "KeyCase.Portable.exe", StringComparison.OrdinalIgnoreCase))
            return Path.Combine(appFolder, "Data", "shortcuts.json");

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "KeyCase", "shortcuts.json");
    }

    public static Library Load(string path)
    {
        if (!File.Exists(path)) return Library.Empty();
        using var input = File.OpenRead(path);
        var library = JsonSerializer.Deserialize<Library>(input, Json);
        if (library?.Preferences is null || !ValidMenu(library.Pages, library.Favorites) ||
            library.DeleteHistory is { } history && (history.Count > MenuArrangement.HistoryLimit ||
                history.Any(backup => backup is null || backup.DeletedPage is null || !ValidMenu(backup.Pages, backup.Favorites))))
            throw new InvalidDataException("捷徑設定的格式有誤。");

        NormalizeShortcuts(library.Pages, library.Favorites);
        if (library.DeleteHistory is { } backups)
            foreach (var backup in backups)
                NormalizeShortcuts(backup.Pages, backup.Favorites);
        return library;
    }

    private static void NormalizeShortcuts(List<Page> pages, Dictionary<int, Shortcut> favorites)
    {
        foreach (var entries in pages.Select(page => page.Shortcuts).Append(favorites))
        {
            foreach (var (key, item) in entries)
            {
                if (item is { Arguments: not null, WorkingDirectory: not null, Description: not null, Group: not null,
                    IconFile: not null, LegacyWindowTitle: not null, LegacyProcessName: not null,
                    LegacyRectangle: not null, RelativeTo: not null }) continue;
                entries[key] = item with
                {
                    Arguments = item.Arguments ?? "",
                    WorkingDirectory = item.WorkingDirectory ?? "",
                    Description = item.Description ?? "",
                    Group = item.Group ?? "",
                    IconFile = item.IconFile ?? "",
                    LegacyWindowTitle = item.LegacyWindowTitle ?? "",
                    LegacyProcessName = item.LegacyProcessName ?? "",
                    LegacyRectangle = item.LegacyRectangle ?? "",
                    RelativeTo = item.RelativeTo ?? ""
                };
            }
        }
    }

    private static bool ValidSlots(Dictionary<int, Shortcut>? entries, int[] slots) =>
        entries is not null && entries.All(entry => slots.Contains(entry.Key) && entry.Value is { Name: not null, Target: not null });

    private static bool ValidMenu(List<Page>? pages, Dictionary<int, Shortcut>? favorites) =>
        pages is { Count: >= 1 and <= 10 } &&
        pages.All(page => page is { Name: not null } && ValidSlots(page.Shortcuts, Slots)) &&
        ValidSlots(favorites, Favorites);

    internal static bool IsMenuPath(string path) =>
        Path.GetExtension(path).Equals(MenuExtension, StringComparison.OrdinalIgnoreCase);

    internal static Library LoadMenu(string path, Library current)
    {
        using var input = File.OpenRead(path);
        var menu = JsonSerializer.Deserialize<MenuDocument>(input, Json);
        if (menu?.FormatVersion != MenuVersion || !ValidMenu(menu.Pages, menu.Favorites))
            throw new InvalidDataException("這個選單檔的格式或版本無法辨識。");
        NormalizeShortcuts(menu.Pages, menu.Favorites);
        return current with
        {
            Pages = menu.Pages, Favorites = menu.Favorites, MenuPath = Path.GetFullPath(path), MenuDirty = false
        };
    }

    internal static void SaveMenu(string path, Library library)
    {
        if (!IsMenuPath(path)) throw new InvalidDataException("請使用 .keycase 副檔名儲存選單。");
        SaveFile(Path.GetFullPath(path), new MenuDocument(MenuVersion, library.Pages, library.Favorites));
    }

    public static void Save(string path, Library library) => SaveFile(path, library);

    private static void SaveFile<T>(string path, T content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = File.Create(temp))
            {
                JsonSerializer.Serialize(stream, content, Json);
                stream.Flush(flushToDisk: true);
            }
            if (File.Exists(path))
                File.Replace(temp, path, path + ".bak");
            else
                File.Move(temp, path);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    public static Library Import(string path, Library current)
    {
        using var input = XmlReader.Create(path, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = 8_000_000
        });
        var root = XDocument.Load(input).Root ?? throw new InvalidDataException("檔案沒有內容。");
        var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        if (root.Name.LocalName == "FavoritesBarData")
            return current with { Favorites = ReadShortcuts(root, Favorites, folder) };

        if (root.Name.LocalName != "TabControlData")
            throw new InvalidDataException("請選擇 MaxLauncher 的 .mld 或 favorites.cfg。");

        var imported = root.Elements().Where(element => element.Name.LocalName == "Tab")
            .ToDictionary(element => Number(element, "ID"));
        if (imported.Keys.Any(id => id is < 0 or > 9))
            throw new InvalidDataException("資料檔包含無法辨識的分頁鍵。");

        var last = imported.Count == 0 ? 0 : imported.Keys.Max(id => id == 0 ? 10 : id);
        var pages = Enumerable.Range(1, last).Select(number =>
            imported.TryGetValue(number % 10, out var element)
                ? new Page(OrDefault(Value(element, "Text"), $"分頁 {number % 10}"), ReadShortcuts(element, Slots, folder))
                : new Page($"分頁 {number % 10}", [])).ToList();
        return current with { Pages = pages.Count == 0 ? Library.Empty().Pages : pages };
    }

    private static Dictionary<int, Shortcut> ReadShortcuts(XElement parent, int[] slots, string folder)
    {
        Dictionary<int, Shortcut> entries = [];
        foreach (var element in parent.Elements().Where(element => element.Name.LocalName == "Button"))
        {
            var slot = Number(element, "ID");
            if (!slots.Contains(slot)) throw new InvalidDataException($"無法辨識按鍵編號 {slot}。");
            var target = Value(element, "Filename");
            var group = Value(element, "GroupID");
            if (target.Length == 0 && group.Length == 0) continue;
            var name = OrDefault(Value(element, "Text"), OrDefault(Path.GetFileName(target.TrimEnd('\\', '/')), group));
            entries.Add(slot, new Shortcut(name, target, Value(element, "Arguments"), Value(element, "WorkingDirectory"),
                Value(element, "Description"), Value(element, "RunAsAdmin") is "true" or "1",
                Number(element, "WindowStyle", 0), group, Value(element, "IconFile"), Number(element, "IconIndex", 0),
                Number(element, "WindowStyleEx", 0), Value(element, "WindowTitle"), Value(element, "WindowProcessName"),
                Value(element, "WindowRect"), folder));
        }
        return entries;
    }

    private static string Value(XElement element, string name) =>
        element.Elements().FirstOrDefault(candidate => candidate.Name.LocalName == name)?.Value ?? "";

    private static int Number(XElement element, string name, int fallback = -1) =>
        int.TryParse(Value(element, name), out var number) ? number : fallback;

    private static string OrDefault(string value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value;
}
