# 桌面寵物播放器（DesktopPet）

一支通用的 Windows 桌面寵物程式。`DesktopPet.exe` 會讀旁邊 `pet\` 資料夾裡的圖，換一包圖就換一隻寵物，程式本身不用改。

## 不想自己弄？用網頁版

**[Windows 桌面小精靈製作器（網頁版）](https://www.coolkidlab.com/workflows/windows-desktop-pet-builder.html)**：照頁面上的指令請 ChatGPT 把你的寵物畫成動作圖，把圖丟進網頁，網頁會去背、切好、連同這支程式打包成 zip 給你下載。圖片只在你的瀏覽器裡處理，不會上傳。

網頁打包時抓的就是這個 repo `player\` 資料夾裡的四個檔，內容與同版本 Release 的附件逐位元相同。

## 第一次執行會看到 Windows 警告

這支程式沒有購買程式碼簽章，所以第一次點開時 Windows 會跳出「Windows 已保護您的電腦」。按「其他資訊」再按「仍要執行」就能開。開了「智慧型應用程式控制」的電腦可能會直接擋下，沒有略過按鈕。

不放心的話，原始碼在 `src\DesktopPet.cs`，可以照下面的方式自己建置。

## 核對檔案沒被動過

`player\SHA256SUMS.txt` 列了四個檔的指紋。在放 exe 的資料夾開 PowerShell：

```powershell
Get-FileHash .\DesktopPet.exe -Algorithm SHA256
```

印出來的值跟清單一樣，就是這裡發布的原檔。兩個 NAudio DLL 跟 NuGet 官方套件 2.3.0（netstandard2.0）裡的檔案內容相同。

從 1.1.0 起，`DesktopPet.exe` 由 GitHub Actions 從這個 repo 的原始碼建置，每個 [Release](https://github.com/Coolkidlab-Yin/desktop-pet-player/releases) 都附出處證明。裝了 GitHub CLI 可以驗這個檔案確實是這裡的建置流程產出的：

```powershell
gh attestation verify .\DesktopPet.exe --repo Coolkidlab-Yin/desktop-pet-player --signer-workflow Coolkidlab-Yin/desktop-pet-player/.github/workflows/release.yml
```

程式啟動時會自己核對旁邊兩個 NAudio DLL 的指紋，不符就不執行；資料夾裡多出 `DesktopPet.exe.config` 也會拒絕啟動。官方下載來源與回報方式見 [SECURITY.md](SECURITY.md)。

想把桌寵分享給朋友，只傳 `pet\` 資料夾就好，程式請對方自己到網頁版或這裡下載。別人轉傳的 exe 沒辦法確認有沒有被動過。

## 圖包格式

`pet\` 是一層資料夾，檔名固定，圖一律用透明背景的 PNG。

| 檔名 | 必備？ | 用途 |
|---|---|---|
| `idle.png` | 必備 | 正面待機圖 |
| `pet.ini` | 選用 | 寵物名字，內容寫 `name=名字`（UTF-8）。沒有就叫「桌面小精靈」 |
| `icon.ico` | 選用 | 右下角系統匣的圖示，沒有就用 Windows 預設圖示 |
| `gaze-up-left.png` `gaze-up.png` `gaze-up-right.png` `gaze-left.png` `gaze-right.png` `gaze-down-left.png` `gaze-down.png` `gaze-down-right.png` | 選用 | 頭跟著滑鼠轉。八張要齊才會啟用，正中間那格用 `idle.png` |
| `nod-up.png` `nod-down-1.png` `nod-down-2.png` `nod-down-3.png` `nod-rebound.png` | 選用 | 跟著電腦播的音樂點頭。五張要齊才會出現「音樂律動」選單 |
| `walk-right.png` | 選用 | 有這張才會走路 |
| `stand-right.png` | 選用 | 走路的第二格；沒有就只用 `walk-right.png` |
| `run-right.png` | 選用 | 有這張才會跑步（跑步第二格借用 `walk-right.png`，沒有就只用自己） |
| `sit.png` `sleep.png` `cuddle.png` | 選用 | 坐下、睡覺、撒嬌，各自獨立，有哪張就會做哪個動作 |

規則：

- 側面圖（檔名有 `-right` 的）一律畫成臉朝右，往左走時程式會自己翻面。
- 所有圖都用原始像素大小、貼齊底部置中顯示。圖比 420×390 大時會等比例縮小。
- 缺哪張圖就不做那個動作，選單也不會出現那一項。
- 缺 `idle.png` 或有圖解不開時，程式會跳訊息告訴你是哪個檔案。
- 每張圖每邊最多 2048 像素、檔案 10 MB 以內，而且必須是 PNG。超過就不讀，免得別人傳來的怪圖把記憶體吃光。

## 它會做什麼、不會做什麼

- 會讀：exe 旁邊的 `pet\` 資料夾（或你用 `--pet`、環境變數另外指定的資料夾）。圖包路徑不能是網路位置：`\\伺服器\資料夾` 這種路徑和網路磁碟機都會被拒絕。
- 會寫：`%AppData%\DesktopPetPlayer\settings.ini`（位置、大小等設定）、`%LocalAppData%\DesktopPetPlayer\error.log`（出錯時，超過 1 MB 會清掉重來）。
- 勾選「開機自動啟動」時，會在登錄檔目前使用者的 Run 機碼寫一筆，取消勾選就刪掉。
- 「音樂律動」預設關閉（從 1.0 升級上來的也會先關掉一次）。有音樂點頭圖、而且你在右鍵選單把它打開之後，才會讀電腦正在播放的聲音大小來決定點頭節奏，聲音不會被錄下或存檔。
- 不連網路、不啟動其他程式、不讀鍵盤輸入、不截圖，也不需要系統管理員權限。

## 怎麼移除

1. 有勾「開機自動啟動」的話，先在寵物身上按右鍵取消勾選（這會刪掉登錄檔那一筆）。
2. 在寵物身上按右鍵選「離開」。
3. 刪掉放 `DesktopPet.exe` 的資料夾。
4. 想連設定一起清掉，再刪 `%AppData%\DesktopPetPlayer` 與 `%LocalAppData%\DesktopPetPlayer` 兩個資料夾。

這支程式沒有安裝檔，除了上面列的位置，不會在電腦其他地方留東西。

## 怎麼建置

需要 Windows 內建的 .NET Framework 4.8，不用另外裝東西。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
```

產出 `dist\DesktopPet.exe`。建置不會放任何寵物圖，要自己把圖包放進 `dist\pet\`。建置前會先核對 `lib\naudio\2.3.0\` 兩個 DLL 的指紋。

用 Windows 內建的舊編譯器建，每次的 exe 內容都會有些微不同（編譯器會寫入時間資訊），指紋不會跟發布版一樣，這是正常的。

發布版不是在個人電腦上建的：推 `v*` 標籤時，[GitHub Actions](.github/workflows/release.yml) 用 Visual Studio 附的 Roslyn 編譯器加 `/deterministic` 建置，連建兩次確認結果相同，再產生出處證明並發佈成 Release。想自己重現同一顆 exe，要用同一版編譯器（版本寫在每個 Release 的說明裡）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1 -Compiler "<Roslyn csc.exe 的路徑>" -Deterministic
```

## 命令列參數

| 參數 | 作用 |
|---|---|
| `--pet <資料夾>` | 指定圖包位置。沒給就看環境變數 `DESKTOP_PET_ROOT`，再沒有就用 exe 旁邊的 `pet\` |
| `--demo` | 示範模式，每 4～9 秒做一個動作（平常是 50～300 秒） |
| `--self-test` | 只檢查程式檔案與圖包，不開視窗。回傳 0：都正常；1：圖包有問題；2：已經有一隻在執行；3：程式檔案不完整或被改過 |

`--debug-background`（背景塗成深灰色）與 `--render-test`（把待機畫面存成 PNG）只在除錯建置（`build.ps1 -DebugBuild`）裡有，發布版沒有。

## 授權

MIT。音訊擷取用了 [NAudio](https://github.com/naudio/NAudio)（MIT），授權全文見 `THIRD-PARTY-NOTICES.md`。
