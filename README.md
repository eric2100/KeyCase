# KeyCase

KeyCase 是重新實作的 Windows 快捷啟動器。它延續 MaxLauncher 的鍵盤格操作，用 C#、.NET 11 和 WPF 從頭編寫，介面使用臺灣繁體中文。

## 介面預覽

![KeyCase 主畫面，顯示 F1–F10 常用列、五個分頁，以及含 Chrome、Firefox、7-Zip、LibreOffice 和 VS Code 的鍵盤格](docs/images/keycase-screenshot.png)

畫面使用常見免費軟體的示範選單，包含 Chrome、Firefox、Edge、LibreOffice、VS Code、7-Zip、Everything、Notepad++ 和 PowerToys。

## 開始使用

一般版和可攜版都提供內附 .NET 的版本及輕量版。輕量版需先安裝 [Windows x64 的 .NET 11 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/11.0)，線上更新也會繼續使用輕量版。

1. 解壓縮後，一般版開啟 `KeyCase.exe`，可攜版開啟 `KeyCase.Portable.exe`。啟動後會顯示系統匣圖示，點圖示或按熱鍵即可開啟主畫面。
2. 點空格，或把檔案、資料夾拖進格子。在已設定的格子按右鍵可編輯捷徑，或選「使用檔案總管開啟」查看其來源位置。
3. 按數字鍵 1–0 切換分頁，再按格上的鍵啟動。F1–F10 對應常用列。按 Ctrl + F 搜尋目前分頁和常用列。
4. 用熱鍵喚出 KeyCase。v0.1.6 起再按一次會隱藏視窗。要更換組合，在「設定」點「錄製熱鍵」。

捷徑預設顯示 Windows 取得的程式、資料夾或捷徑圖示。匯入資料中的自訂圖示可讀取時，會優先使用。

若要騰出鍵盤區的空間，可在「設定」關閉「顯示 F1–F10 常用列」。隱藏後仍可按 F1–F10 啟動已設定的常用捷徑。

沒有捷徑且沿用預設名稱的空白分頁，只顯示它對應的數字鍵。

按住已設定的格子可把捷徑拖到另一個格子或上方的 F1–F10 常用列。放到已設定的格子會互換。拖到其他分頁標籤可放進空格，把游標停在分頁標籤上也可切換過去，再選要放的格子。直接拖曳分頁標籤可調整分頁順序，數字快捷鍵會隨順序更新。

在分頁名稱按右鍵即可重新命名或刪除該分頁。每次刪除前會備份整份選單，本機保留最近 10 筆，重開程式後仍可從「選單 → 還原刪除的分頁」使用。還原會把分頁及常用捷徑回復到所選備份，並移除該筆及較新的備份。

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

「設定」的「關閉時最小化」預設啟用，按視窗右上角的 × 會隱藏到工作列右下角的系統匣。取消勾選後，按 × 會直接結束程式。點一下 KeyCase 系統匣圖示可叫回視窗，按右鍵則可選「結束 KeyCase」。若 Windows 把圖示收起，可從工作列的 `^` 展開。

## 開啟與儲存選單

選「選單 → 加入 Windows 常用捷徑」，即可把傳統印表機清單、網路連線等十個系統入口填入 F1–F10。範本只填入對應的空格，已有捷徑的格子會保留。要把變更寫回 `.keycase`，請按「儲存選單」。

工具列的「選單」集中三項檔案操作：

| 操作 | 熱鍵 | 用途 |
| --- | --- | --- |
| 載入選單 | Ctrl + O | 開啟 `.keycase`，或讀取 MaxLauncher 的 `.mld` 和 `favorites.cfg`。 |
| 儲存選單 | Ctrl + S | 存回目前的 `.keycase`。第一次儲存或剛載入 `.mld` 時，會先選擇新檔名。 |
| 另存選單 | Ctrl + Shift + S | 存成另一份 `.keycase`，之後的儲存會寫到新檔。 |

`.keycase` 保存分頁和常用捷徑。程式仍會在背景保留當前工作內容，熱鍵和程式偏好也仍存在本機設定檔。底部會顯示目前的選單檔名，尚未寫回選單檔的變更會標示「未儲存」。

## 從 MaxLauncher 搬過來

在工具列選「選單 → 載入選單」，選擇 MaxLauncher 1.31 的 `.mld` 或 `favorites.cfg`。載入 `.mld` 會取代 KeyCase 的分頁和捷徑。載入 `favorites.cfg` 會取代常用列。兩種檔案都會在取代前提示確認，原檔不會被改寫。

舊檔內的格位、捷徑目標、參數、工作資料夾、視窗狀態、管理員權限與群組會移入。匯入的相對路徑以匯入檔所在資料夾為基準，搬自其他位置的相對路徑可能需要在匯入後重設。進階視窗位置會保留為匯入資料，目前尚未套用。舊主題與視窗外觀設定需在新版重新設定。鍵帽目前顯示美式 QWERTY 標示。

## 線上更新

視窗標題列和「關於」都會顯示目前版本，也可以從「關於」手動檢查更新。手動下載後可在系統匣選「安裝已下載的更新」，或選「結束 KeyCase」時安裝。啟用「全自動靜默更新」後，KeyCase 會在啟動時及背景定期檢查新版。一旦下載並驗證完成，會立即結束舊程序、替換執行檔，再啟動新版。一般版和可攜版都會沿用各自的設定。

版本資訊放在公開的 [KeyCase-Updates](https://github.com/eric2100/KeyCase-Updates) 儲存庫。發行時先上傳 `KeyCase-<版本>-win-x64.exe` 和輕量版 `KeyCase-<版本>-win-x64-shared.exe`，確認可下載後，再更新 `main` 的 `update.json`。這個更新來源只包含發行檔和版本資訊。

## 建置

在 Windows 安裝 .NET 11 SDK 後執行：

```powershell
dotnet build -c Release
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=embedded -o artifacts/win-x64
dotnet publish -c Release -r win-x64 --self-contained false -p:KeyCaseSharedRuntime=true -p:PublishSingleFile=true -p:DebugType=embedded -o artifacts/win-x64-shared
```

發佈可攜版時，將輸出的 `KeyCase.exe` 複製成 `KeyCase.Portable.exe`，與說明和授權檔一併壓縮。

## 來源與授權

操作方式及匯入格式參考 Roberto Concepcion（madproton）的 [MaxLauncher 1.31](https://sourceforge.net/projects/maxlauncher/files/MaxLauncher/1.31.0.0/)。本專案是獨立實作，與原作者無隸屬關係。授權採 [Microsoft Reciprocal License](LICENSE.txt)。
