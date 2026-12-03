# KeyCase

KeyCase 是重新實作的 Windows 快捷啟動器。它延續 MaxLauncher 的鍵盤格操作，用 C#、.NET 11 和 WPF 從頭編寫，介面使用臺灣繁體中文。

## 開始使用

1. 解壓縮後，一般版開啟 `KeyCase.exe`，可攜版開啟 `KeyCase.Portable.exe`。兩版都內附 .NET。
2. 點空格，或把檔案、資料夾拖進格子。要修改已設定的捷徑，請在格上按右鍵。
3. 按數字鍵 1–0 切換分頁，再按格上的鍵啟動。F1–F10 對應常用列。按 Ctrl + F 搜尋目前分頁和常用列。
4. 用熱鍵喚出 KeyCase。v0.1.6 起再按一次會隱藏視窗。要更換組合，在「設定」點「錄製熱鍵」。

捷徑預設顯示 Windows 取得的程式、資料夾或捷徑圖示。匯入資料中的自訂圖示可讀取時，會優先使用。

可設定命令列參數、工作資料夾、啟動群組、視窗狀態與系統管理員權限。

## 熱鍵與設定檔

- **v0.1.6 起**的預設熱鍵是 Alt 加反引號鍵（Esc 下方，可輸入 `~` 的同一鍵）。
- **v0.1.5 及更早版本**的預設熱鍵是 Ctrl + Alt + Space。
- 在「設定」點「錄製熱鍵」，按下新組合後儲存，也可以選擇停用。Windows 保留或其他程式已占用的熱鍵會提示更換。

熱鍵存放在 `shortcuts.json` 的 `Preferences.Hotkey` 欄位。已有儲存值時會優先使用該值，版本更新不會覆蓋自訂熱鍵。

| 版本 | 設定檔位置 |
| --- | --- |
| 一般版 | `%LOCALAPPDATA%\KeyCase\shortcuts.json` |
| 可攜版 | 執行檔旁的 `Data\shortcuts.json`，第一次儲存時建立 |
| 使用 `portable.flag` 的舊式可攜模式 | 執行檔旁的 `shortcuts.json` |

每次儲存會保留上一份 `.bak`。搬移可攜版時，請把執行檔與存放設定的資料夾一併複製。

v0.1.6 起，按視窗右上角的 × 會隱藏到工作列右下角的系統匣。按一下 KeyCase 圖示可叫回視窗。要完整退出，請在圖示上按右鍵並選「結束 KeyCase」。若 Windows 把圖示收起，可從工作列的 `^` 展開。

## 從 MaxLauncher 搬過來

在 KeyCase按「匯入舊設定」，選擇 MaxLauncher 1.31 的 `.mld` 或 `favorites.cfg`。匯入 `.mld` 會取代 KeyCase的分頁和捷徑。匯入 `favorites.cfg` 會取代 KeyCase的常用列。兩種匯入都會先請你確認，原檔不會被改寫。

舊檔內的格位、捷徑目標、參數、工作資料夾、視窗狀態、管理員權限與群組會移入。匯入的相對路徑以匯入檔所在資料夾為基準，搬自其他位置的相對路徑可能需要在匯入後重設。進階視窗位置會保留為匯入資料，目前尚未套用。舊主題與視窗外觀設定需在新版重新設定。鍵帽目前顯示美式 QWERTY 標示。

## 線上更新

在「關於」可查看目前版本，或手動檢查更新。v0.1.6 起，下載後可在系統匣選「安裝已下載的更新」，或選「結束 KeyCase」時安裝。在「設定」可選擇「全自動靜默更新」，KeyCase 會在啟動時及背景定期檢查、下載並驗證更新。程式離開前景至少一分鐘，或電腦閒置至少五分鐘後，若沒有設定等對話框開著，會自行安裝並重新開啟。一般版和可攜版都會沿用各自的設定。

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
