# 鍵匣

鍵匣是重新實作的 Windows 快捷啟動器。它延續 MaxLauncher 的鍵盤格操作，用 C#、.NET 11 和 WPF 從頭編寫，介面使用臺灣繁體中文。

## 開始使用

1. 下載 Windows x64 版並解壓縮整個資料夾，執行 `KeyCase.exe`。
2. 點空格，或把檔案、資料夾拖進格子。要修改已設定的捷徑，請在格上按右鍵。
3. 按數字鍵 1–0 切換分頁，再按格上的鍵啟動。F1–F10 對應常用列。按 Ctrl + F 搜尋目前分頁和常用列。
4. Ctrl + Alt + Space 可喚出鍵匣。若快速鍵有衝突，請在「設定」更換。

可設定命令列參數、工作資料夾、啟動群組、視窗狀態與系統管理員權限。程式預設把設定存到 `%LOCALAPPDATA%\KeyCase\shortcuts.json`，每次儲存會保留上一份 `.bak`。要使用可攜模式，啟動前請在執行檔旁建立一個空白的 `portable.flag`。

## 從 MaxLauncher 搬過來

在鍵匣按「匯入舊設定」，選擇 MaxLauncher 1.31 的 `.mld` 或 `favorites.cfg`。匯入 `.mld` 會取代鍵匣的分頁和捷徑。匯入 `favorites.cfg` 會取代鍵匣的常用列。兩種匯入都會先請你確認，原檔不會被改寫。

舊檔內的格位、捷徑目標、參數、工作資料夾、視窗狀態、管理員權限與群組會移入。匯入的相對路徑以匯入檔所在資料夾為基準，搬自其他位置的相對路徑可能需要在匯入後重設。自訂圖示及進階視窗位置會保留為匯入資料，這一版尚未套用。舊主題與視窗外觀設定需在新版重新設定。鍵帽目前顯示美式 QWERTY 標示。

## 建置

在 Windows 安裝 .NET 11 SDK 後執行：

```powershell
dotnet build -c Release
dotnet publish -c Release -r win-x64 --self-contained true -o artifacts/win-x64
```

## 來源與授權

操作方式及匯入格式參考 Roberto Concepcion（madproton）的 [MaxLauncher 1.31](https://sourceforge.net/projects/maxlauncher/files/MaxLauncher/1.31.0.0/)。本專案是獨立實作，與原作者無隸屬關係。授權採 [Microsoft Reciprocal License](LICENSE.txt)。
