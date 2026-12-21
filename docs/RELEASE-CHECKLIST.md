# 發佈前最終手動驗證(M5)

全部由使用者手動執行,Claude 不跑任何真實清理。細節與指令見 `docs/M4-VERIFICATION.md` 對應章節。
腳本一律:`powershell -ExecutionPolicy Bypass -File scripts\<name>.ps1`

## 階段 1:發佈與靜態檢查(系統管理員 PowerShell)
- [x] `scripts\verify.ps1` 通過(Claude,2026-12-20:206 測試、format 乾淨;GitHub CI 兩次成功)
- [x] `scripts\publish.ps1` 產出 zip 與 SHA256SUMS(Claude,2026-12-20;zip 含 exe、LICENSE、THIRD-PARTY-NOTICES.md,雜湊與 SUMS 一致)
- [x] exe 版本資訊:Product=WinMemCleaner、Version=1.0.0、Company/Copyright=hsieh_hulk;manifest 含 requireAdministrator;確定未簽章(Claude)
- [x] 手動:解壓到全新資料夾後啟動:新圖示正常(使用者確認 2026-12-20)
- [x] 手動:匯入非設定檔 JSON 被拒絕、匯出成功有提示、縮小留工作列/X 收系統匣(使用者確認 2026-12-20)

## 階段 1b:安裝程式(系統管理員,於測試機或可還原的環境)
- [ ] `WinMemCleaner-Setup-<版本>.exe`:預設路徑為 `C:\Program Files\WinMemCleaner`,選資料夾頁顯示管理員專用提醒
- [ ] 選 `D:\Tools` 這類非 Program Files 路徑 → 出現確認視窗(預設「否」);選 `C:\Users\...` → 出現強烈警告
- [ ] 在沒有 .NET 10 Desktop Runtime 的環境執行 → 出現警告且可選擇繼續
- [ ] 安裝結束頁勾選「Launch WinMemCleaner」→ 跳出 UAC 後程式正常啟動(不可出現 code 740)
- [ ] 安裝後啟動,於設定勾選開機啟動 → `schtasks /Query /TN WinMemCleaner` 存在,且 `C:\Windows\Temp` 沒有殘留 `WinMemCleaner-*` 目錄
- [ ] 以相同版本覆蓋安裝(程式執行中)可成功;解除安裝會結束程式、移除排程工作,並詢問是否刪除設定
- [ ] 解除安裝後 `C:\Program Files\WinMemCleaner` 已不存在、`schtasks /Query /TN WinMemCleaner` 查無工作

## 階段 2:設定與邊界(App 已啟動)
- [ ] 匯入/匯出對話框:取消、壞檔、不可寫位置的提示(M4 §3 標「手動」項)
- [ ] settings.json 改亂碼後啟動 → 回預設、不閃退(M4 §4)
- [ ] 一般終端機 + UAC 按「否」→ 無殭屍程序
- [ ] 快速連按清理 → 「已有清理進行中,略過」

## 階段 3:會真的清理(需你明確同意)
- [ ] 情境 B:定時 1 分鐘 + 輕量,30 分鐘(M4 §5)
- [ ] 閾值觸發 >90% 後進入冷卻,log 不重複刷

## 階段 4:電源與開機(筆電需拔/插電)
- [ ] 睡眠 → 喚醒 ×3(長睡眠至少 1 次),監控與自動清理仍運作(情境 C)
- [ ] 勾選開機啟動 → 重開機:自動啟動、最小化、無 UAC(M4 §2)
- [ ] 路徑漂移、工作被刪、取消勾選、殘留工作(M4 §2)

## 階段 5:長時間與視窗
- [ ] 情境 D:主視窗開關 ×100、設定視窗 ×50,GDI/USER 恆定
- [ ] (選用)情境 A 延長至 8 h

## 階段 6:相容性
- [x] Windows 10:**未測**(沒有設備),README 已註明僅在 Windows 11 驗證

## 收尾
- [ ] 全部通過後,由你指示才 commit、tag `v1.0.0`
