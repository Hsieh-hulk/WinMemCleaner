# M4 驗證手冊(手動)

Claude 只跑建置與單元測試。以下項目會真的啟動程式或清理記憶體,**全部由你手動執行**。

> 本機 PowerShell 執行原則停用腳本,請一律用:
> `powershell -ExecutionPolicy Bypass -File scripts\<name>.ps1`

## 1. 建置與發佈

- [ ] `scripts\verify.ps1` 全部通過(Release 建置、測試、format 檢查)
- [ ] `scripts\publish.ps1` 產出 `artifacts\WinMemCleaner-1.0.0-win-x64.zip` 與 `.SHA256SUMS.txt`
- [ ] zip 解壓到乾淨資料夾,以系統管理員啟動:系統匣出現圖示,主視窗標題列與工作列顯示新圖示(綠底 M)
- [ ] exe 右鍵 → 內容 → 詳細資料:版本 1.0.0、產品名稱、說明有值
- [ ] (選用)`-SelfContained` 版本在沒有 .NET 10 的機器能啟動
- [ ] 簽章:目前不簽。有憑證後:`publish.ps1 -SignThumbprint <sha1> -TimestampUrl <rfc3161-url>`,再用 `signtool verify /pa` 驗證
- 公司名稱(`Company`)與版權字串在 `WinMemCleaner.App.csproj` 目前是占位值,發佈前請改成你要的

## 2. 開機啟動(M4 修正過)

- [ ] 設定 → 勾選「開機時自動啟動」→ 儲存,log 出現「已建立開機啟動工作」
- [ ] 提升權限的終端機執行 `schtasks /Query /TN WinMemCleaner /XML`,確認:
  - `<ExecutionTimeLimit>PT0S</ExecutionTimeLimit>`
  - `<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>`、`<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>`
  - `<RunLevel>HighestAvailable</RunLevel>`、`<Arguments>--minimized</Arguments>`
- [ ] 重新開機(筆電請拔電源再開一次):自動啟動、最小化在系統匣、沒有 UAC 提示
- [ ] 路徑漂移:關閉程式 → 把資料夾移到別處 → 啟動新位置的 exe → 數秒內 log 出現「排程工作路徑與目前程式不符,已重新建立」;再 query 一次確認 Command 已更新
- [ ] 工作被手動刪除後重啟程式 → log 出現「排程工作不存在,已重新建立」
- [ ] 取消勾選 → 工作消失(`schtasks /Query /TN WinMemCleaner` 失敗)
- [ ] 設定關閉但殘留工作(手動用舊版建立)→ 啟動後 log 出現「已移除殘留的排程工作」
- [ ] `scripts\Remove-Startup.ps1` 在系統管理員 PowerShell 可獨立刪除工作;`-RemoveData` 會把 `%AppData%\WinMemCleaner` 移到資源回收筒
- 路徑含非 ASCII 字元(如中文資料夾)時,`schtasks /Query /XML` 輸出的編碼可能使比對不符,結果是每次啟動重建一次工作(無害);若發生請回報,再改成其他比對方式

## 3. 設定視窗:匯入/匯出(M3 遺留)

資料與驗證邏輯已由單元測試涵蓋(`SettingsServiceTests`,2026-12-20,194 個測試通過);對話框與 UI 本身仍需手動(標「手動」)。

- [x] 匯出是可讀 JSON、列舉為名稱字串(測試 `Export_WritesReadableJsonWithEnumNames`)
- [ ] 手動:匯出到桌面後開檔確認
- [x] 匯出→匯入全部欄位一致(`ExportThenImport_PreservesEveryField`)
- [ ] 手動:改值後匯入,UI 全部恢復,按確定後 `settings.json` 一致
- [x] 匯入壞 JSON、空檔、純空白、null、陣列、非法列舉、二進位檔 → 回傳 false、設定不變、不拋例外
- [ ] 手動:上述情況的提示視窗文字
- [ ] 手動:對話框按取消 → 無任何變化
- [x] 匯出到不可寫位置(目錄路徑、檔案當資料夾、非法字元)→ 回傳 false、有錯誤訊息、不拋例外
- [ ] 手動:`C:\Windows\System32` 的提示視窗
- [x] 匯入含 `explorer`、`dwm`、`System`、`Registry` 的檔 → 不會留成使用者項目,仍有效排除
- [x] 匯入超出範圍值與無效快捷鍵 → 被修正為合法值

## 4. 邊界與穩定性

- [ ] 把 `%AppData%\WinMemCleaner\settings.json` 改成亂碼後啟動 → 回預設、log 有「設定檔損毀」警告、不閃退
- [ ] 一般(未提權)終端機啟動 exe 並在 UAC 按「否」→ 不會留下殭屍程序;以未提權方式取得的 log/訊息明確(`IsElevated=false` 的情境,可用 `dotnet run` 於非系統管理員終端機觀察)
- [ ] 系統使用率自然升高到 >90%(開大量分頁/IDE):閾值觸發一次後進入冷卻,log 不重複刷
- [ ] 快速連按快捷鍵 / 「立即清理」按鈕:log 出現「已有清理進行中,略過」,不會疊加
- [ ] 睡眠 → 喚醒 3 次:log 出現「系統已喚醒:已重設…」,之後 tooltip 持續更新、自動清理仍會觸發
- [ ] Windows 10 與 11 各一次(沒有 Win10 就在此註明「未測」)

## 5. 長時間運行(soak)

準備:以系統管理員啟動 App,另開**系統管理員 PowerShell**:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\Watch-Process.ps1 -DurationHours 2
```

腳本每 30 秒寫一列 CSV(預設在 `%TEMP%\WinMemCleaner-soak-*.csv`):PrivateMB、WorkingSetMB、Handles、Threads、GdiObjects、UserObjects、CpuPercent。

| 情境 | 設定 | 時間 |
|---|---|---|
| A 純閒置 | 預設設定,不手動操作 | 2 h(暖機 1 h 後觀察 1 h;原訂 8 h,2026-12-20 與使用者同意縮短,緩慢洩漏可能抓不到) |
| B 自動清理 | 定時 1 分鐘 + 輕量模式(**會真的清理**) | 30 min |
| C 睡眠/喚醒 | A 進行中睡眠再喚醒 ≥ 3 次 | — |
| D 視窗開關 | 主視窗開/關 100 次、設定視窗開/關 50 次(前後各取一次 GDI/USER) | — |

驗收標準(暖機後):

| 指標 | 標準 |
|---|---|
| PrivateMB 增長 | ≤ 10 MB,且無單調上升趨勢 |
| Handles 增長 | ≤ 50 且穩定 |
| GdiObjects / UserObjects | 整段維持恆定(±5) |
| CPU(閒置平均) | < 0.5%,無週期性尖峰(清理期間除外) |
| 睡眠喚醒後 | 監控與自動清理仍運作 |

結果記錄:

| 情境 | 日期 | 起始 → 結束 Private / Handles / GDI / USER | CPU 平均 | 通過? |
|---|---|---|---|---|
| A | 2026-12-20 12:55–14:55(2 h,觀察 13:55–14:55) | Private 15.0 → 16.1 MB(斜率約 1.0 MB/h,2 h 內 13.8–16.1)/ Handles 406 → 406 / GDI 35 → 35 / USER 53 → 53 | 平均 0.0035%,最大 0.01% | 通過(僅涵蓋 2 h,慢速洩漏未涵蓋) |
| B | | | | |
| C | | | | |
| D | | | | |

## 6. 清理預設組合定案(M4b)

目前預設是暫定:輕量 = Low-Priority Standby + Modified Page + System File Cache;標準 = 輕量 + Standby;深度 = 全部。
**拿到下表數據前不要改程式。**

方法:固定情境(瀏覽器 20+ 分頁 + IDE 已開),每個預設各跑 3 次。用**系統管理員終端機**:

```powershell
dotnet run --project src/WinMemCleaner.Cli -- status
dotnet run --project src/WinMemCleaner.Cli -- clean --actions lowpriority,modified,filecache
```

(`standby` 加入標準;`all` 為深度。`clean` 會真的清理。)清理後 1–2 分鐘內重開分頁、切換視窗,主觀判斷是否卡頓。

| 預設 | 次數 | 淨釋放 | 耗時 | 清理後是否卡頓 |
|---|---|---|---|---|
| 輕量 | 1/2/3 | 239.0 MB(第 1 次) | 0.20 s | 未回報 |
| 標準 | 1/2/3 | 33.8 MB(第 1 次;Standby 3.7 GB → 0、系統快取 3.4 GB → 10 MB) | 0.48 s | 未回報 |
| 深度 | 1/2/3 | 4.4 GB(第 1 次;處理 351 個程序、失敗 18、排除 4;Standby 事前已被清空) | 11.23 s | 未回報 |

2026-12-20 實測(Win 11,31.8 GB RAM,各預設只跑 1 次,依輕量 → 標準 → 深度連續執行,非獨立情境):

- 「淨釋放」是可用記憶體差值,而 Windows 的可用記憶體已包含 Standby,所以清 Standby 幾乎不會增加可用量(標準只有 33.8 MB),卻丟掉 3.7 GB 檔案快取。
- 深度的 4.4 GB 主要來自 Working Set 修剪(執行前 Standby 僅 21 MB);這些頁面之後會被程式缺頁取回。
- 因為連續執行,標準與深度的起始狀態受前一次影響,數據不能直接互相比較。

填完後再決定 `CleanPresets.cs` 與 `AppSettings.CleanActions` 預設,並同步更新對應測試。

## 7. 已由單元測試模擬的部分(2026-12-20,206 個測試通過)

下列用假 API 與假時鐘驗證邏輯,**不等於**真機驗證;真機項目仍依上面各節手動做。

| 項目 | 測試 | 涵蓋 | 未涵蓋 |
|---|---|---|---|
| B 定時清理 | `Schedule_ThirtyMinutesAtOneMinute_CleansOncePerMinuteWithoutPressure` | 30 分鐘、每 1 分鐘 → 剛好 30 次,不依賴記憶體壓力 | 真實清理的效果與資源增長 |
| C 睡眠喚醒 | `Resume_*`(3 個) | 喚醒後重設計時器,不會立即補跑過期排程;閾值進度被捨棄後仍可再觸發;沒有 Reset 時會誤觸發(說明為何要 Reset) | `PowerModeChanged` 事件本身、實際睡眠 |
| 路徑漂移 / 工作遺失 / 殘留 | `Decide_*`(StartupTaskDefinitionTests) | 路徑相符不動作、路徑不符/工作不存在重建、設定關閉移除、XML 壞掉重建、重建後再對帳為 no-op | 實際 `schtasks` 呼叫、搬移資料夾、重開機 |
| 匯入/匯出 | 見第 3 節 | 資料與驗證邏輯 | 對話框與提示視窗 |
