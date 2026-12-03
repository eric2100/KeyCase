# KeyCase

KeyCase 是重新實作的 Windows 快捷啟動器。它延續 MaxLauncher 的鍵盤格操作，用 C#、.NET 11 和 WPF 從頭編寫，介面使用臺灣繁體中文。

## 開始使用

1. 解壓縮後，一般版開啟 `KeyCase.exe`，可攜版開啟 `KeyCase.Portable.exe`。兩版都內附 .NET。
2. 點空格，或把檔案、資料夾拖進格子。要修改已設定的捷徑，請在格上按右鍵。
3. 按數字鍵 1–0 切換分頁，再按格上的鍵啟動。F1–F10 對應常用列。按 Ctrl + F 搜尋目前分頁和常用列。
4. Ctrl + Alt + Space 可喚出 KeyCase。在「設定」點「錄製熱鍵」，按下新的組合，或選擇停用。Windows 保留或其他程式已占用的熱鍵會提示更換。

捷徑預設顯示 Windows 取得的程式、資料夾或捷徑圖示。匯入資料中的自訂圖示可讀取時，會優先使用。

可設定命令列參數、工作資料夾、啟動群組、視窗狀態與系統管理員權限。一般版把設定存在 `%LOCALAPPDATA%\KeyCase\shortcuts.json`。可攜版第一次儲存後，會在執行檔旁建立 `Data\shortcuts.json`，搬家時請一起複製整個資料夾。每次儲存都會保留上一份 `.bak`。早期自行建立 `portable.flag` 的資料夾仍沿用原設定位置。

## 從 MaxLauncher 搬過來

在 KeyCase按「匯入舊設定」，選擇 MaxLauncher 1.31 的 `.mld` 或 `favorites.cfg`。匯入 `.mld` 會取代 KeyCase的分頁和捷徑。匯入 `favorites.cfg` 會取代 KeyCase的常用列。兩種匯入都會先請你確認，原檔不會被改寫。

舊檔內的格位、捷徑目標、參數、工作資料夾、視窗狀態、管理員權限與群組會移入。匯入的相對路徑以匯入檔所在資料夾為基準，搬自其他位置的相對路徑可能需要在匯入後重設。進階視窗位置會保留為匯入資料，目前尚未套用。舊主題與視窗外觀設定需在新版重新設定。鍵帽目前顯示美式 QWERTY 標示。

## 線上更新

在「關於」可查看目前版本，或手動檢查更新。手動下載的更新會在關閉程式時安裝。在「設定」可選擇「全自動靜默更新」，KeyCase 會在啟動時及背景定期檢查、下載並驗證更新。程式離開前景至少一分鐘，或電腦閒置至少五分鐘後，若沒有設定等對話框開著，會自行安裝並重新開啟。一般版和可攜版都會沿用各自的設定。

版本資訊放在公開的 [KeyCase-Updates](https://github.com/eric2100/KeyCase-Updates) 儲存庫。發行時先上傳 `KeyCase-<版本>-win-x64.exe`，確認可下載後，再更新 `main` 的 `update.json`。這個更新來源只包含發行檔和版本資訊。

## 建置

在 Windows 安裝 .NET 11 SDK 後執行：

```powershell
dotnet build -c Release
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=embedded -o artifacts/win-x64
```

發佈可攜版時，將輸出的 `KeyCase.exe` 複製成 `KeyCase.Portable.exe`，與說明和授權檔一併壓縮。

## 來源與授權

操作方式及匯入格式參考 Roberto Concepcion（madproton）的 [MaxLauncher 1.31](https://sourceforge.net/projects/maxlauncher/files/MaxLauncher/1.31.0.0/)。本專案是獨立實作，與原作者無隸屬關係。授權採 [Microsoft Reciprocal License](LICENSE.txt)。
