# 德軍總部：新秩序（Wolfenstein: The New Order） 繁體中文補丁

《德軍總部：新秩序（Wolfenstein: The New Order）》的繁體中文補丁與翻譯編輯工具。

- 玩家：到 [Releases](../../releases) 下載「玩家安裝包」即可。
- 翻譯者：用 `TC_Patch_Tool` 編輯翻譯、打包並安裝到遊戲。

## 玩家安裝

1. 從 Releases 下載 `玩家安裝包.zip` 並解壓縮。
2. 把 `bink2w64.dll` 和 `TNO_TCPatch` 資料夾複製到遊戲資料夾（`WolfNewOrder_x64.exe` 所在的地方），選「取代」。
3. 啟動遊戲。

遊戲資料夾可從 Steam 遊戲庫 → 對遊戲按右鍵 → 管理 → 瀏覽本機檔案 開啟（Steam App ID：201810）。

### 解除安裝

刪除遊戲資料夾裡的 `TNO_TCPatch` 資料夾，再用 Steam「驗證遊戲檔案完整性」還原 `bink2w64.dll`。

## 修改翻譯

1. 把整個 `TC_Patch_Tool` 資料夾放進遊戲資料夾。
2. 雙擊 `繁中補丁工具.exe`，先按「① 編輯翻譯」，再按「② 套用到遊戲」。
3. 要發給別人就按「產生玩家安裝包」。

詳細說明見 [使用說明](TC_Patch_Tool/使用說明.txt)。沒有安裝遊戲也能編輯翻譯和產生安裝包。

## 目錄結構

| 路徑 | 說明 |
|---|---|
| `TC_Patch_Tool/繁中補丁工具.exe` | 編輯、打包、安裝工具 |
| `TC_Patch_Tool/資料/繁中文本.lang` | 繁體中文翻譯 |
| `TC_Patch_Tool/資料/英文文本.lang` | 英文原文（對照用） |
| `TC_Patch_Tool/資料/bink2w64.dll`、`TNO_TCPatch.dll` | 補丁載入器與補丁本體 |
| `原始碼/` | 工具原始碼 |

## 自行編譯工具

在 `原始碼` 資料夾執行，再把產生的 exe 放回 `TC_Patch_Tool`：

```
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:winexe /codepage:65001 /out:繁中補丁工具.exe /resource:editor.html,editor.html /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll *.cs
```

## 聲明

- 本專案為玩家自製的非官方補丁，僅供學習交流，請勿用於商業用途。
- 使用前請先擁有正版遊戲。
- 《Wolfenstein》為 Bethesda Softworks / MachineGames 的商標與著作；`bink2w64.dll` 為 RAD Game Tools 的元件，補丁程式改自遊俠網（ALI213）簡體中文補丁。相關權利屬於原權利人，如有疑慮請聯絡移除。
