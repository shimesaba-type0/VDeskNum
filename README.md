# VDeskNum

Windows 11 のタスクトレイに「今いる仮想デスクトップの番号」を表示するだけの小さなツールです。

- トレイアイコンに現在の番号を数字で表示
- アイコンにマウスを乗せると `仮想デスクトップ 2 / 4` のように全体数も表示
- 切り替え通知などの余計な機能はなし

非公開の COM API は使わず、レジストリ（`HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops` など）を読むだけなので、Windows Update で壊れにくい作りにしています。

## 使い方

1. [Releases](../../releases) から `VDeskNum.exe` をダウンロード
2. 実行するとタスクトレイに番号が出ます
3. 終了はアイコンを右クリック →「終了」

> 署名していない exe なので、初回は SmartScreen の警告が出ることがあります。「詳細情報」→「実行」で起動できます。

### アイコンを常に表示する

Windows 11 では新しいトレイアイコンが「^」の中に隠れます。
設定 → 個人用設定 → タスクバー → その他のシステムトレイアイコン で VDeskNum をオンにしてください。

### ログイン時に自動起動する

`Win + R` → `shell:startup` で開くフォルダに `VDeskNum.exe` のショートカットを置いてください。

## 自分でビルドする

.NET SDK は不要です。Windows に標準で入っている csc でビルドできます。

コマンドプロンプト / PowerShell:

```
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe -target:winexe -codepage:65001 -out:VDeskNum.exe VDeskNum.cs
```

Git Bash:

```bash
/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe -target:winexe -codepage:65001 -out:VDeskNum.exe VDeskNum.cs
```

## リリース手順（メンテナ向け）

`v*` 形式のタグを push すると、GitHub Actions がビルドして Releases に exe を添付します。

```bash
git tag v1.0.0
git push origin v1.0.0
```

## 動作環境

- Windows 11（Windows 10 でも動く想定）

## ライセンス

[MIT License](LICENSE)
