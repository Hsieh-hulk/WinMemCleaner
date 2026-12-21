<p align="center">
  <img src="assets/icon-1024.png" alt="WinMemCleaner logo" width="128">
</p>

<h1 align="center">WinMemCleaner</h1>

<p align="center">
  <a href="README.md">English</a> |
  <strong>繁體中文</strong>
</p>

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

### 核對下載檔案是否完整(選用,建議)
Release 頁面除了安裝程式,還附有一個 `WinMemCleaner-<版本>-win-x64.SHA256SUMS.txt`。它記錄了每個檔案的「SHA-256 雜湊值」(可以想成檔案的指紋)。自己算出下載檔案的指紋,和它比對,若完全相同,就代表檔案沒有損毀、也沒有被中途換掉。

1. 把安裝程式(例如 `WinMemCleaner-Setup-1.0.0.exe`)和 `.SHA256SUMS.txt` 都下載到同一個資料夾(例如「下載」)。
2. 在該資料夾的空白處按右鍵,選「在終端機中開啟」(或「在此處開啟 PowerShell 視窗」)。
3. 貼上下面指令,按 Enter(檔名請換成你實際下載的檔名):
   ```powershell
   Get-FileHash .\WinMemCleaner-Setup-1.0.0.exe -Algorithm SHA256
   ```
4. 畫面會顯示一串英數字(`Hash` 欄位)。用記事本打開 `.SHA256SUMS.txt`,找到同一個檔名那一行,行首也有一串英數字。
5. 兩串相同(大小寫不分)=檔案正常,可以安裝;只要有任何一個字不同,請**不要執行**,刪除後重新下載,仍不同請到 GitHub 回報。

`.SHA256SUMS.txt` 每行的格式是 `雜湊值  檔名`。zip 版也一樣,把指令中的檔名換成 zip 的檔名即可。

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
