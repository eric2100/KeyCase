namespace KeyCase;

internal static class WindowsFavorites
{
    internal static int FillEmpty(Dictionary<int, Shortcut> favorites)
    {
        var system = Environment.SystemDirectory;
        var control = System.IO.Path.Combine(system, "control.exe");
        var mmc = System.IO.Path.Combine(system, "mmc.exe");
        Shortcut[] shortcuts =
        [
            new("傳統印表機清單", System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "shell:PrintersFolder"),
            new("網路連線", control, "ncpa.cpl", system),
            new("程式和功能", control, "appwiz.cpl", system),
            new("音效裝置", control, "mmsys.cpl", system),
            new("裝置管理員", mmc, "devmgmt.msc", system),
            new("磁碟管理", mmc, "diskmgmt.msc", system),
            new("Windows 服務", mmc, "services.msc", system),
            new("電源選項", control, "powercfg.cpl", system),
            new("工作管理員", System.IO.Path.Combine(system, "Taskmgr.exe")),
            new("顯示設定", "ms-settings:display")
        ];
        var added = 0;
        for (var index = 0; index < shortcuts.Length; index++)
            if (favorites.TryAdd(LibraryFile.Favorites[index], shortcuts[index]))
                added++;
        return added;
    }
}
