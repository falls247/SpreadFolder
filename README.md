# SpreadFolder

登録したフォルダをサイドバーに並べ、マウスを乗せていくだけでサブフォルダの中身を何階層でもたどれる Windows ネイティブアプリです。表示されたファイルはクリックで開けます。

## 主な機能

使い方の詳しい説明は **[マニュアル（docs/manual/index.html）](docs/manual/index.html)**、挙動と設定の全項目は [詳細仕様](docs/specification.md) にあります。

- カードにマウスを載せるだけで中身の一覧が広がり、フォルダの行に止まるたびに次の階層が横に開く。ファイルは画像・Office・テキスト・PDF・ZIP などをその場でプレビュー
- サイドバーにクイック アクセス・登録ファイル・登録フォルダ・登録ペイン・PC（クラウド・ドライブ・ネットワーク・ごみ箱）。登録はドラッグ（タブ列のタブからも）で、名前の変更・移動にも追従。折りたたんだ登録グループや節（登録フォルダ・登録ペイン・ブックマーク・PC）の見出しにマウスを乗せると、中身を同じアイコンのまま一覧に出し、そこからサブフォルダをたどれる。サイドバーを隠していても、ウィンドウの左端にマウスを寄せると半透明で重ねて開く
- 1 本のタブ列と、最大 8 つ（設定で 2〜8、既定 4）のペインに分けた表示（Web ページのタブも分けられる）。ペイン調整モード（Ctrl + Shift + P）でペインを閉じる・好きな方向へ伸ばす・辺を動かす・ドラッグで入れ替える（空のペインとも）。表示していないタブに止まると、そのタブの並べ替えどおりに中身をのぞける
- F11 でタイトルバーを消した全画面表示（設定 → 表示でも切り替え）
- エクスプローラーのようなアドレス欄（フォルダ名に止まると中身の一覧、パスの入力、`cmd`・`wsl` などの実行、設定で Google・Bing・Yahoo! JAPAN の WEB 検索）
- タブごとの並べ替え・表示（カード / 詳細表示）・ピン留め、名前・本文・重複ファイルの検索
- ファイルが次々にできるフォルダで、自動更新のたびに最新の項目（並びの末尾）を選び続ける追従モード（Shift + F5・更新ボタンを下へドラッグ）
- ドラッグでの移動・コピー（エクスプローラー・ほかのアプリとの間でも。表示していないタブへ落としてそのフォルダへも）、切り取り・貼り付け・名前の変更、ごみ箱への削除と元に戻す（Ctrl + Z）
- タブの中の Web ページ表示（ブックマークはサイトのアイコン付きで、フォルダにまとめられ、行をペインへドラッグして並べられる。ブックマークのフォルダ・登録グループ・登録フォルダ・登録ペインのアイコンは色を選べる）、キーボードだけの操作、テーマ・文字の大きさ・常駐モード

## 必要な環境

- Windows 10 22H2 / Windows 11（x64）
- 配布用の exe（`publish.bat` で作る single-file exe）を動かすだけなら、.NET のインストールは不要です（.NET を同梱）
  - `publish.bat framework` で作る .NET を同梱しない exe だけは、使う PC に .NET 10 デスクトップ ランタイム（x64）が必要です
- Web ページのタブには Microsoft Edge WebView2 ランタイムが要ります（Windows 11 には入っています。ない PC でもほかの機能は使えます）
- ソースからビルドするときは .NET SDK 10（`dotnet --list-sdks` で 10.0.x が出ること）

## 動かし方

### ダウンロードして使う

コンパイル済みの exe は [Releases の最新版](https://github.com/falls247/SpreadFolder/releases/latest) にあります。インストールは不要で、ダウンロードした exe をそのまま起動できます。

| ファイル | 内容 |
|---|---|
| `SpreadFolder-<版>-win-x64.exe` | **迷ったらこれ**（約 73 MB）。.NET を同梱しているので、.NET を入れていない PC でも動く |
| `SpreadFolder-<版>-win-x64-uncompressed.exe` | .NET 同梱・圧縮なし（約 164 MB）。起動直後のメモリが少し少ない |
| `SpreadFolder-<版>-win-x64-framework-dependent.exe` | .NET を同梱しない exe（約 17 MB。起動を速くする事前コンパイル済みのコードを含むため数 MB にはならない）。[.NET 10 デスクトップ ランタイム（x64）](https://dotnet.microsoft.com/download/dotnet/10.0) が必要 |

exe には署名をしていないため、初めて開くときに Windows の警告（SmartScreen）が出ることがあります。

### exe を作って使う

リポジトリのフォルダで実行します（エクスプローラーから `publish.bat` をダブルクリックしても同じです）。

```powershell
.\publish.bat
```

`dist\SpreadFolder.exe`（約 73 MB）ができます。この 1 ファイルだけで動くので、ダブルクリックで起動します。
新しく作った exe を初めて起動するときは、ウイルス対策ソフトのスキャンで 30〜40 秒ほどかかることがあります（2 回目からは約 1.4 秒）。

### ソースから起動する

Debug ビルドして起動します。

```powershell
.\run.bat
```

`run.bat` を使わずに、dotnet のコマンドで起動することもできます。

```powershell
dotnet run --project src/SpreadFolder.App
```

テスト・配布用の exe の種類・本番のデータを汚さずに試す方法などは [開発ガイド](docs/development.md) にあります。

## データの置き場所

設定・登録フォルダ・利用記録・ピン留めなどは `%LOCALAPPDATA%\SpreadFolder\` に保存します。ファイルの一覧と中身は [詳細仕様の「データの置き場所」](docs/specification.md#1-データの置き場所) にあります。

改名前の旧版（0.10.0 まで）のデータは自動では引き継ぎません。両方のアプリを終了してから `tools\migrate-data.ps1` を実行すると、設定・登録・ブックマークなどをコピーできます（[詳細仕様の「データの置き場所」](docs/specification.md#1-データの置き場所)）。

## 使っているライブラリ

- [PdfPig](https://github.com/UglyToad/PdfPig)（Apache License 2.0）：PDF の本文の読み取り
- [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet)（MIT License）
- [Microsoft.Web.WebView2](https://www.nuget.org/packages/Microsoft.Web.WebView2)（BSD 3-Clause 形式のライセンス）：Web ページのタブ
