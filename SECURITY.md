# 安全說明

## 官方下載來源只有兩個

1. 網頁版製作器：<https://www.coolkidlab.com/workflows/windows-desktop-pet-builder.html>
2. 這個 repo 的 [Releases](https://github.com/Coolkidlab-Yin/desktop-pet-player/releases) 與 `player\` 資料夾

其他網站、論壇、雲端硬碟、影片說明欄裡的 `DesktopPet.exe` 都不是這裡發布的。這支程式沒有安裝檔、不會自動更新、不需要關閉防毒、不需要系統管理員權限，也不會要你輸入任何帳號密碼。看到有人這樣要求，那就不是原版。

## 核對你手上的檔案

每個版本的 Release 都附 `SHA256SUMS.txt`。在放 exe 的資料夾開 PowerShell：

```powershell
Get-FileHash .\DesktopPet.exe -Algorithm SHA256
```

印出來的值要跟該版本的清單一樣。

從 1.1.0 起，正式版由 GitHub Actions 從公開的原始碼建置，並附出處證明（記錄這個檔案是哪個 commit、哪個建置流程產生的）。裝了 [GitHub CLI](https://cli.github.com/) 可以這樣驗：

```powershell
gh attestation verify .\DesktopPet.exe --repo Coolkidlab-Yin/desktop-pet-player --signer-workflow Coolkidlab-Yin/desktop-pet-player/.github/workflows/release.yml
```

驗證通過代表這個檔案確實是這個 repo 的發佈流程（`release.yml`）產出的，沒有在中途被換過。`player\` 資料夾與網頁版給的檔案，跟同版本 Release 的附件逐位元相同，所以也驗得過。

`DesktopPet.exe` 啟動時會核對旁邊兩個 NAudio DLL 的指紋，不符就不執行。資料夾裡如果多出 `DesktopPet.exe.config`，程式也會拒絕啟動。

這兩道檢查擋的是「原版 exe 旁邊被塞了別的東西」。exe 本身被換掉的話它們幫不上忙，那種情況要靠上面的指紋與出處證明來分辨。目前 exe 還沒有 Windows 認得的數位簽章，所以第一次執行會看到 SmartScreen 警告。

## 這支程式會做什麼

完整清單在 [README](README.md#它會做什麼不會做什麼)。重點：不連網路、不啟動其他程式、不讀鍵盤輸入、不截圖。

## 回報安全問題

請用 GitHub 的[私下回報](https://github.com/Coolkidlab-Yin/desktop-pet-player/security/advisories/new)，不要開公開的 issue。會在 7 天內回覆。

如果你在別的地方看到被改過的 `DesktopPet.exe`，也歡迎用同一個管道告知，附上你取得檔案的網址與檔案的 SHA-256。

## 支援的版本

只維護最新版。
