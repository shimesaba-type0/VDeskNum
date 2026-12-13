<p align="center"><img src="assets/icon.svg" width="160" alt="VDeskNum logo"></p>

# VDeskNum

**日本語** | [English](README.en.md) | [やさしい にほんご](README.easy-ja.md)

Windows 11 のタスクトレイに「今いる仮想デスクトップの番号」を表示するだけの小さなツールです。

- トレイアイコンに現在の番号を大きく表示し、その下のバーで「全体のうち今どこにいるか」を表示
- 表示形式は「番号＋位置バー」（既定）と「分数（3/8）」から選べる
- フォントと文字サイズを変更できる
- アイコンにマウスを乗せると `仮想デスクトップ 3 / 8` のように表示
- 切り替え通知などの余計な機能はなし

非公開の COM API は使わず、レジストリ（`HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops` など）を読むだけなので、Windows Update で壊れにくい作りにしています。

## 使い方

1. [Releases](../../releases) から `VDeskNum-v<バージョン>.zip` をダウンロードして展開
2. 実行すると設定ウィンドウが開きます。プレビューを見ながら設定して「この設定で起動」を押すと、タスクトレイに常駐します（「起動しない」なら何もせずに終了します）
3. 常駐中に設定を変えたいときは、トレイアイコンを右クリック →「設定...」（ダブルクリックでも開きます）。exe をもう一度起動しても開きます
4. 終了はアイコンを右クリック →「終了」

> 署名していない exe なので、初回は SmartScreen の警告が出ることがあります。「詳細情報」→「実行」で起動できます。
>
> ダウンロードした zip が改ざんされていないかは、リリースに載っている SHA256 と照合できます（PowerShell）:
>
> ```powershell
> Get-FileHash .\VDeskNum-v1.0.0.zip -Algorithm SHA256
> ```

### 設定

設定ウィンドウで次の項目を変更できます。プレビューには、今いるデスクトップの位置で実際のアイコンが表示されます。設定は `HKCU\Software\VDeskNum` に保存され、次回起動時も引き継がれます。

| 項目 | 内容 |
|---|---|
| 表示形式 | 「番号＋位置バー」（既定）/「分数（3/8）」 |
| フォント | 数字のフォントとスタイル（太字・斜体）（ダイアログのサイズ指定は使いません） |
| 文字サイズ | 100%（アイコンいっぱい）〜 60% |
| ログイン時に自動起動する | オン/オフを切り替え（`HKCU\Software\Microsoft\Windows\CurrentVersion\Run` に登録。管理者権限は不要） |

位置バーはデスクトップ10枚までは区切り表示、11枚以上は1本のバー上のマーカーで位置を示します。

#### 参考: もし 42 枚開いたら

実際のアイコン（32px）を4倍に拡大したものです。2桁でも数字は自動で縮んで収まり、バーはマーカー表示に切り替わります。

![42枚開いたときの表示例](assets/example-42.png)

### アイコンを常に表示する

Windows 11 では新しいトレイアイコンが「^」の中に隠れます。次の手順で常に表示できます。

1. 「設定」を開く（`Win + I`）
2. 「個人用設定」→「タスクバー」を開く
3. 「その他のシステムトレイアイコン」を開く
4. 一覧の VDeskNum をオンにする

### ログイン時に自動起動する

設定ウィンドウで「ログイン時に自動起動する」をオンにしてください。ログイン時は設定ウィンドウを出さずに、そのままタスクトレイに常駐します。
exe を別の場所に移動した場合は、移動先で起動してもう一度オンにすると登録し直されます。
使うのをやめるときは、exe を削除する前にオフにしておくと自動起動の登録が残りません。表示の設定（`HKCU\Software\VDeskNum`）も消したい場合は、レジストリエディターで削除してください。

## 自分でビルドする

.NET SDK は不要です。Windows に標準で入っている csc でビルドできます。

コマンドプロンプト / PowerShell:

```
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe -target:winexe -codepage:65001 -win32icon:VDeskNum.ico -out:VDeskNum.exe VDeskNum.cs
```

Git Bash:

```bash
/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe -target:winexe -codepage:65001 -win32icon:VDeskNum.ico -out:VDeskNum.exe VDeskNum.cs
```

## リリース手順（メンテナ向け）

1. `VDeskNum.cs` 冒頭の `AssemblyVersion` / `AssemblyFileVersion` / `AssemblyInformationalVersion` を新しいバージョンに更新して main にマージ
2. 同じバージョンのタグを push すると、GitHub Actions がビルドして、exe・LICENSE・README をまとめた `VDeskNum-<タグ>.zip` と SHA256 を Releases に添付します（タグとソースのバージョンが違うとビルドが失敗します）。先に GitHub の画面でリリースを作ってあれば、本文はそのままで zip だけを添付します

ビルド成果物（Artifacts）の zip 名にも `VDeskNum-v1.0.0` のようにこのバージョンが入ります。

- `v1.0.0-beta.1` のように `-` を含むバージョンは、プレリリースとして公開されます（`AssemblyVersion` / `AssemblyFileVersion` は数字のみなので `1.0.0.0` のまま）
- `release-notes/<タグ>.md` を置いておくと、その内容がリリースノートになります

```bash
git tag v1.0.0
git push origin v1.0.0
```

## 動作環境

- Windows 11（動作確認済み）
- Windows 10 は未確認です。仕組み上動く可能性はありますが、サポート対象外です

## ライセンス

[MIT License](LICENSE)
