<img src="assets/icon-1024.png" alt="WinMemCleaner logo" width="96" align="right">

# WinMemCleaner

輕量級 Windows 記憶體清理與監控工具(C# / .NET 10 / WinForms)。

## 功能
- 手動清理:主視窗按鈕、系統匣選單、全域快捷鍵
- 自動清理:使用率閾值(持續 N 秒)與定時,附冷卻時間
- 系統匣動態使用率圖示與 Tooltip
- 排除清單(預設保護 `System`、`Registry`、`dwm.exe`、`explorer.exe`),設定可匯出/匯入

## 需求
- Windows 11 x64(已驗證)。Windows 10 理論上支援,但**尚未測試**
- .NET 10 Desktop Runtime(或使用 self-contained 版本)
- 需要系統管理員權限(清理 Standby/系統快取所需)

## 安裝
建議使用安裝程式 `WinMemCleaner-Setup-<版本>.exe`(於 GitHub Releases 下載):
- 預設安裝到 `C:\Program Files\WinMemCleaner`。本程式會以系統管理員身分執行並於登入時自動啟動,**務必安裝在只有管理員能寫入的位置**;若他人能替換 exe,就等於取得系統管理員權限。
- 選擇其他資料夾時,安裝程式會要求你確認該資料夾僅限管理員寫入;選在使用者目錄(下載、桌面等)底下會出現強烈警告。
- 解除安裝會一併移除開機啟動的排程工作,並詢問是否刪除設定與記錄。

免安裝的 zip 僅供進階使用者:請解壓縮到 `C:\Program Files` 這類僅限管理員寫入的位置,**不要**放在下載資料夾或桌面再啟用開機啟動。

下載後請用 `SHA256SUMS.txt` 核對雜湊值。

## 建置與測試
```powershell
dotnet build WinMemCleaner.sln
dotnet test
powershell -ExecutionPolicy Bypass -File scripts\verify.ps1
```

## 注意事項
- 清理 Working Set 會讓程式之後需要從磁碟重新載入頁面,可能短暫變慢;預設使用輕量組合。
- 1.0.0 未做程式碼簽章,SmartScreen 或防毒軟體可能警告(程式需提權並呼叫系統內部 API)。
- 發佈驗證清單見 `docs/RELEASE-CHECKLIST.md`。

## 授權
程式碼採 MIT,見 `LICENSE`。

應用程式圖示來自 Flaticon(作者 [Magnific](https://www.magnific.com)),依 Flaticon License 需標註出處,且**不在** MIT 範圍內,詳見 `THIRD-PARTY-NOTICES.md`。

Icons made by [Magnific](https://www.magnific.com) from [www.flaticon.com](https://www.flaticon.com/).
