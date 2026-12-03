namespace KeyCase;

internal readonly record struct SlotAddress(int? PageIndex, int Key);

internal static class MenuArrangement
{
    internal const int HistoryLimit = 10;

    internal static Library? DeletePage(Library library, int index, DateTimeOffset created)
    {
        if (library.Pages.Count < 2 || index < 0 || index >= library.Pages.Count) return null;
        var backup = new MenuBackup(created, library.Pages[index].Name, library.Pages, library.Favorites, library.MenuPath);
        var history = (library.DeleteHistory ?? []).Append(backup).TakeLast(HistoryLimit).ToList();
        return library with
        {
            Pages = library.Pages.Select((page, oldIndex) => (page, oldIndex))
                .Where(entry => entry.oldIndex != index)
                .Select((entry, newIndex) => RenameDefaultPage(entry.page, entry.oldIndex, newIndex)).ToList(),
            DeleteHistory = history
        };
    }

    internal static Library? RestoreDeletion(Library library, int index)
    {
        if (library.DeleteHistory is not { } history || index < 0 || index >= history.Count) return null;
        var backup = history[index];
        return library with
        {
            Pages = backup.Pages, Favorites = backup.Favorites, MenuPath = backup.MenuPath,
            MenuDirty = true, DeleteHistory = history.Take(index).ToList()
        };
    }

    internal static Library? MoveShortcut(Library library, SlotAddress from, SlotAddress to)
    {
        if (from == to) return null;
        var source = Entries(library, from);
        var destination = Entries(library, to);
        if (source is null || destination is null || !source.TryGetValue(from.Key, out var shortcut)) return null;

        var sourceCopy = new Dictionary<int, Shortcut>(source);
        var destinationCopy = from.PageIndex == to.PageIndex
            ? sourceCopy : new Dictionary<int, Shortcut>(destination);
        if (destination.TryGetValue(to.Key, out var replaced)) sourceCopy[from.Key] = replaced;
        else sourceCopy.Remove(from.Key);
        destinationCopy[to.Key] = shortcut;

        var pages = library.Pages.ToList();
        var favorites = library.Favorites;
        if (from.PageIndex is int sourcePage) pages[sourcePage] = pages[sourcePage] with { Shortcuts = sourceCopy };
        else favorites = sourceCopy;
        if (to.PageIndex is int destinationPage) pages[destinationPage] = pages[destinationPage] with { Shortcuts = destinationCopy };
        else favorites = destinationCopy;
        return library with { Pages = pages, Favorites = favorites };
    }

    internal static SlotAddress? FindOpenSlot(Library library, SlotAddress from, int pageIndex)
    {
        if (pageIndex < 0 || pageIndex >= library.Pages.Count || from.PageIndex == pageIndex) return null;
        var destination = library.Pages[pageIndex].Shortcuts;
        if (LibraryFile.Slots.Contains(from.Key) && !destination.ContainsKey(from.Key))
            return new SlotAddress(pageIndex, from.Key);
        var key = LibraryFile.Slots.FirstOrDefault(key => !destination.ContainsKey(key));
        return key == 0 ? null : new SlotAddress(pageIndex, key);
    }

    internal static Library? ReorderPage(Library library, int from, int to)
    {
        if (from == to || from < 0 || to < 0 || from >= library.Pages.Count || to >= library.Pages.Count)
            return null;
        var order = Enumerable.Range(0, library.Pages.Count).ToList();
        order.RemoveAt(from);
        order.Insert(to, from);
        return library with
        {
            Pages = order.Select((previous, current) =>
                RenameDefaultPage(library.Pages[previous], previous, current)).ToList()
        };
    }

    internal static int ShiftedPageIndex(int current, int from, int to)
    {
        if (current == from) return to;
        if (from < current && current <= to) return current - 1;
        if (to <= current && current < from) return current + 1;
        return current;
    }

    private static Page RenameDefaultPage(Page page, int previous, int current) =>
        previous != current && page.Name == $"分頁 {(previous + 1) % 10}"
            ? page with { Name = $"分頁 {(current + 1) % 10}" }
            : page;

    private static Dictionary<int, Shortcut>? Entries(Library library, SlotAddress address) =>
        address.PageIndex is int index
            ? index >= 0 && index < library.Pages.Count && LibraryFile.Slots.Contains(address.Key)
                ? library.Pages[index].Shortcuts : null
            : LibraryFile.Favorites.Contains(address.Key) ? library.Favorites : null;
}
