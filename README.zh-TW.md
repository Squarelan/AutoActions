# AutoActions

[English](README.md) | [简体中文](README.zh-CN.md) | **繁體中文**

## 簡介

AutoActions 可在 **Windows 10/11** 上自動執行顯示器、音訊與程式動作。建立設定檔並指派給應用程式後，即可在應用程式啟動、關閉、取得焦點或失去焦點時執行對應動作。

本儲存庫為 [Squarelan/AutoActions](https://github.com/Squarelan/AutoActions)，是 [Codectory/AutoActions](https://github.com/Codectory/AutoActions) 的中文化分支。目前桌面介面採用 **WPF + .NET 10 + WPF-UI 4.3.0** 與 Fluent 風格，並非原生 WinUI 3 應用程式。

## 下載與使用

從 [1.11.4 發行頁面](https://github.com/Squarelan/AutoActions/releases/tag/1.11.4)下載 **1.11.4**：

| 架構 | 自含式下載套件 |
| --- | --- |
| x64 | [Release_AutoActions_1.11.4_x64.zip](https://github.com/Squarelan/AutoActions/releases/download/1.11.4/Release_AutoActions_1.11.4_x64.zip) |
| x86 | [Release_AutoActions_1.11.4_x86.zip](https://github.com/Squarelan/AutoActions/releases/download/1.11.4/Release_AutoActions_1.11.4_x86.zip) |

兩種 ZIP 套件皆已包含所需執行階段，**使用發行版不必另行安裝 .NET**。

1. 依 Windows 架構下載套件，將整份壓縮檔解壓縮至可寫入的資料夾。
2. 執行 `AutoActions.exe`，建立設定檔並指派應用程式，選擇需要的事件與動作。
3. 可視需要啟用登入時自動啟動，或建立動作捷徑。啟用「關閉至系統匣」時，關閉主視窗後仍會繼續執行；請透過系統匣選單完全結束程式。

### 安全升級

升級前請**完全結束舊版，並備份整個安裝目錄**，包含 `UserSettings.json`。請保留設定、日誌、備份與自訂檔案。手動更新時，僅在 AutoActions 已停止執行的情況下，將新套件解壓縮至安裝目錄，並保留上述使用者檔案。

- **從 1.11.0、1.11.1、1.11.2 或 1.11.3 升級：**支援透過圖形化更新程式進行程式內更新；若選擇此方式，請先完成備份，再重新開啟舊版啟動更新。
- **從 1.10.2 升級：**首次更新仍由已安裝的舊版更新程式執行。它能讀取新套件的 **14 項精確檔名清理允許清單**，但此次更新**不具備**新版更新程式的交易式回復保護。
- 清理僅針對已知的過時程式檔案，不會將所有未包含於新套件的檔案一律刪除；未知的設定、日誌與自訂檔案不會遭到全面掃除。
- **尚未實際執行完整的 1.10.2 端對端升級流程。**相容性檢查並不代表能保證所有電腦皆可無損升級；確認新安裝正常前，請保留完整備份。

詳見[歷史升級相容性分析及其限制](docs/verification/2026-09-08-upgrade-compatibility.md)與[精確檔名清理的後續記錄](docs/verification/2026-09-08-font-tray-upgrade.md)。前者包含清理清單為空時的歷史快照，並非目前套件的清理政策。

## 1.11.4 改進

**2026-12-26 緊急修正**解決 **1.11.3** 引入的 WPF `DataBindEngine` 繫結回歸問題：

- **恢復設定頁開關與下拉式選單顯示：**`1.11.3` 誤將 `DisplayManagerBase.GlobalAutoActions` 改為唯讀屬性，而 `MonitorManagerView.xaml` 的 `ToggleSwitch.IsChecked` 預設為 `TwoWay` 繫結，觸發例外中斷後續繫結佇列，導致設定頁顯示為空（既有 `UserSettings.json` 並未遺失）。本版恢復 `GlobalAutoActions` setter 轉發至 `SelectedHDR`，將 `MonitorManagerView.xaml` 與 `StatusView.xaml` 的唯讀開關改為 `Mode=OneWay`，並新增 `AuditFix.MonitorManagerAndSettingsBindingsSucceed`。

本版驗證結果請參閱[1.11.4 發行驗證記錄](docs/verification/2026-12-26-release-1.11.4.md)。

## 1.11.3 改進

**2026-12-26 維護與安全性修訂**以 **1.11.2** 為基礎，集中修復處理程序比對、底層互通、更新程式安全與穩定性問題：

- **精確可執行檔路徑比對：**按需透過 `QueryFullProcessImageName` 查詢受監控處理程序的完整路徑，避免不同資料夾中同名 `.exe` 互相誤觸發設定檔；當路徑無法讀取（如反作弊/PPL）或設定為 `.lnk` 時平滑退回名稱比對。同時修正 `ApplicationFrameHost` 前景 UWP 視窗識別。
- **原生 HDR、顯示器、音訊與圖示互通修復：**重寫 `HDRController.dll`（修正 Windows 11 24H2 組建編號 `26100`、`UseNewApi()` 呼叫、`QueryActiveDisplayConfig` 真實長度與目標篩選、`_GetColorDepth` 與記憶體洩漏）；恢復 `DEVMODEA` 156 位元組循序配置、Optimus/非 NVIDIA 容錯與執行緒安全 `DisplayManager`；修正 CoreAudio `IMMEndpoint` `[PreserveSig]`、`Blob`/`PropVariant` 配置、COM 釋放、AB-BA 死結與音量回呼重入；將 `IconHelper.SHFILEINFO` 修正為 `CharSet.Unicode` 以符合 `SHGetFileInfoW`，消除讀取圖示時約 340 位元組的堆疊緩衝區溢位與 x86 `AccessViolationException` 當機。
- **更新程式安全強化與相依套件升級：**在初始請求與每次手動重新導向時強制 HTTPS 與受信任 GitHub 網域白名單（`github.com` / `*.githubusercontent.com`），加入閒置逾時、下載與解壓縮大小/項目上限、`QueryFullProcessImageName` PID 驗證、唯讀屬性清理與範圍受限的重解析點檢查。`Newtonsoft.Json` 由 `13.0.1` 升級至 `13.0.4`（修復 CVE-2024-21907，目前 0 項已知漏洞）。
- **生命週期、介面與回歸測試：**修正 `FixAssignments` 無窮迴圈、背景服務/設定生命週期、系統匣跨執行緒封送與資源釋放、`ApplicationItem` GDI+ 檔案鎖定洩漏、XAML/佈景主題一致性、建置指令碼與在地化細節，移除多餘的已追蹤暫存檔，並新增 **18 項回歸測試**（`Process.*` 與 `AuditFix.*`，總計 **328 項**）。

本版具體結果與限制請參閱[1.11.3 發行驗證記錄](docs/verification/2026-12-26-release-1.11.3.md)。**介面版面較 1.11.2 未變**，下方仍沿用 1.11.2 示範截圖；Windows 10、實體 HDR 硬體、多顯示器 DPI 切換及完整 `1.10.2` 端對端升級未在本輪實機認證。

## 1.11.2 改進

**2026-09-10 修訂**以 **1.11.0 既有的 Fluent 介面與圖形化更新程式**為基礎，並保留 **1.11.1 的系統匣與視窗穩定性改進**：

- **更新程式支援四種語言：** **46 則介面文案**支援英文、德文、簡體中文與繁體中文。由主程式啟動時，透過子處理程序環境沿用主程式的 `CurrentUICulture`；獨立啟動則沿用系統文化設定。技術例外詳細內容保留原文，**既有 4/5 參數升級協定不變**。
- **Windows 11 原生圓角：**主視窗、標準對話方塊與更新程式請求 `DWMWCP_ROUND`；圓角半徑，以及最大化、Snap 貼齊時的直角行為均由系統決定。
- **修正標題列按鈕重複：**由 `WindowChrome` 獨佔 DWM 玻璃邊距，Mica 輔助程式不再覆寫，包含資訊、日誌等實際 `DialogService.ShowDialog` 模態路徑。
- **圓角透明多尺寸圖示：**ICO 包含 **16/20/24/32/40/48/64/96/128/256 px 共 10 種尺寸**，外角透明；64 px 以下（含）使用簡潔波形，96 px 以上（含）保留完整字標。
- **啟動與升級提示圖片圓角：**原圖採用 **16 DIP 圓角**、外角透明，**不改變顯示時長**。

本版具體結果與限制請參閱[1.11.2 發行驗證記錄](docs/verification/2026-09-10-release-1.11.2.md)。**Windows 10 與實體顯示器的 DPI 切換尚未全面認證。**

## 1.11.1 改進

**2026-09-09 的介面與穩定性修訂**包含：

- **更精簡的系統匣選單：**一級選單寬度從約 **132 DIP** 起；二級選單穩定對齊父項目，接近螢幕邊緣時自動朝另一側展開。
- **視窗狀態記憶：**主視窗記住尺寸、位置與最大化狀態。儲存失敗時保留待儲存狀態以供重試；移動或調整視窗大小不再觸發顯示器或音訊設定更新。
- **原生視窗轉場與標題列回饋：**WPF 視窗框架保留 Windows 原生最小化、最大化及還原轉場支援；標題列按鈕提供 **120 毫秒**狀態回饋，並遵循 Windows 系統動畫設定。此時間指按鈕回饋，不代表 Windows 視窗轉場具有固定時長。
- **保留既有操作方式：**關閉至系統匣及圖形化更新程式仍可使用。

已檢查的行為與已知限制，請參閱[介面與穩定性驗證記錄](docs/verification/2026-09-09-ui-polish.md)。

## 功能

| 功能 | 說明 |
| --- | --- |
| 設定檔與事件 | 將動作組合為設定檔，在應用程式啟動、關閉、取得焦點或失去焦點時執行。 |
| 顯示器動作 | 切換 HDR、變更解析度、更新率與色彩深度，並選擇要控制的顯示器。 |
| 音訊動作 | 變更預設播放或錄音裝置。 |
| 程式動作 | 執行程式或指令碼，或強制結束執行中的處理程序。 |
| 參照動作 | 重複使用既有設定檔中的動作。 |
| 應用程式指派 | 將同一個設定檔指派給多個應用程式。 |
| 動作捷徑 | 從狀態檢視或系統匣選單執行動作。 |
| 相容性模式（重新啟動） | 針對要求啟動前先開啟 HDR 的遊戲，例如《電馭叛客 2077》，在首次偵測時結束處理程序、啟用 HDR，再重新啟動。 |
| 自動啟動與系統匣 | 在使用者登入時啟動，主視窗關閉至系統匣後繼續執行。 |
| 圖形化更新程式 | 透過圖形介面更新，使用前請留意上述升級注意事項。 |

## 螢幕截圖

以下為最新 **1.11.2** 的**真實 WPF 介面**截圖，使用示範設定擷取。畫面介面語言為**簡體中文**，未使用私人設定；並非上游歷史版本 1.9.6 的圖片。系統匣圖片將兩個真實彈出視窗依實測位置組合；組合圖與 `RenderTargetBitmap`（RTB）圖片僅展示 WPF 版面配置和狀態，不認證原生 DWM 圓角、Mica 合成或系統動畫軌跡。

![AutoActions 1.11.2 淺色主視窗，使用簡體中文介面與示範設定](Screenshots/1.11.2/main-light.png)

*主視窗 — 淺色主題。*

![AutoActions 1.11.2 深色主視窗，使用簡體中文介面與示範設定](Screenshots/1.11.2/main-dark.png)

*主視窗 — 深色主題。*

![AutoActions 1.11.2 淺色系統匣選單，使用示範設定](Screenshots/1.11.2/tray-light.png)

*精簡系統匣選單 — 淺色主題。*

![AutoActions 1.11.2 示範設定檔的顯示器動作編輯器](Screenshots/1.11.2/display-action.png)

*顯示器動作編輯器。*

![AutoActions 1.11.2 圖形化更新程式，使用簡體中文介面](Screenshots/1.11.2/updater.png)

*圖形化更新程式。*

## 語言

可在**程式內的設定頁面**選擇介面語言：

- **Automatic** — 依 Windows 系統地區設定自動選擇。
- **English**
- **Deutsch**
- **简体中文**（`zh-Hans`）
- **繁體中文**（`zh-Hant`）

**變更語言後請重新啟動 AutoActions。**支援手動選擇語言，不限於跟隨 Windows 系統語言。

## 建置與驗證

先備條件：Windows、**PowerShell 7**、**.NET 10 SDK** 及 **Visual Studio Desktop C++ 工具鏈**。`Build.ps1` 預設使用 **v143**。請自行備妥必要工具；指令碼不會自動安裝缺少的 SDK、執行階段或 C++ 工具鏈。

請在 PowerShell 7 中，從儲存庫根目錄執行：

```powershell
.\scripts\run_verification.ps1 -Platforms x64 -Configurations Release
.\Build.ps1 -Publish -Platforms x64,x86 -OutputRoot .\Releases\1.11.4
```

- 若使用其他**已安裝**的 C++ 工具鏈，請在 `Build.ps1` 命令加上 `-PlatformToolset`，例如 `-PlatformToolset v145`。
- 發佈流程**拒絕覆寫輸出目錄中既有的套件**；若目標套件已存在，請改用其他輸出目錄。
- 執行 **x86 測試**需要 **x86 .NET 10 Desktop Runtime**；若未安裝，可在 `run_verification.ps1` 加上 `-BuildOnly`，僅檢查編譯、不執行回歸測試。這項開發需求不適用於執行自含式 ZIP 發行版。
- 建置成功不代表所有測試通過。互動式桌面驗證可能觸發既有的 `Fluent.ActionEditor` 前景視窗控制代碼斷言；實際驗證範圍與限制請參閱[1.11.4 驗證結果](docs/verification/2026-12-26-release-1.11.4.md)及[歷史升級相容性證據](docs/verification/2026-09-08-upgrade-compatibility.md)。

## 授權條款與變更告知

本專案依 [GNU 通用公共授權條款 v3.0](LICENSE) 授權。原始版權 **© Heiko Thome（Codectory）**；中文化由 **Squarelan** 提供。保留上游署名及 GPLv3 授權。

**變更告知（GPL v3 §5a）：**

- **2026-07-21：**Squarelan 新增簡體中文（`zh-Hans`）及繁體中文（`zh-Hant`）翻譯，包含 `ProjectLocales.zh-Hans.resx`、`ProjectLocales.zh-Hant.resx`、`Locale.zh-Hans.resx` 與 `Locale.zh-Hant.resx`，並在對應的 `.csproj` 檔案中註冊。GPL 授權全文（`LicenseContent`）未翻譯，仍回退使用英文。
- **2026-09-09：**本分支納入 **1.11.1** 的 WPF 介面與穩定性修訂：精簡並對齊系統匣選單、視窗狀態儲存與失敗重試、原生視窗轉場支援、標題列按鈕回饋，以及更新的文件與截圖。應用程式仍採用 WPF + .NET 10 + WPF-UI 4.3.0。
- **2026-09-10：** **1.11.2** 新增更新程式四語在地化、Windows 11 原生圓角、重複標題列修正、多尺寸圖示及啟動/升級圖片圓角，並更新文件與截圖。
- **2026-12-26：** **1.11.3** 新增精確處理程序路徑比對、原生 `HDRController.dll`/顯示器/CoreAudio 互通修復、`SHFILEINFO` Unicode ABI 修正（解決 x86 堆疊損毀）、更新程式安全強化、`Newtonsoft.Json 13.0.4`（CVE-2024-21907）、背景服務/系統匣/介面穩定性修正，以及 18 項新回歸測試。
- **2026-12-26：** **1.11.4** 修正 `1.11.3` 中 `GlobalAutoActions` 唯讀 `TwoWay` 繫結中斷設定頁顯示的問題，將唯讀開關改為 `Mode=OneWay`，並新增 `AuditFix.MonitorManagerAndSettingsBindingsSucceed`。
