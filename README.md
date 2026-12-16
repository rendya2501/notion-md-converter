# NotionMarkdownConverter

NotionデータベースのページをMarkdownファイルとしてエクスポートするGitHub Actionsツールです。
公開待ち（Queued）ステータスのページを取得し、Zenn向けのMarkdownに変換してリポジトリに書き出します。

## 機能

- Notionデータベースから公開待ちページを自動取得
- フロントマター（title, description, tags, date, type）を自動生成
- 画像・PDFなどの添付ファイルをローカルにダウンロード
- エクスポート完了後にNotionの公開ステータスを自動更新
- エクスポート件数をGitHub Actionsのoutputとして出力

## 対応ブロック

| ブロック               | 出力形式                                     |
| ---------------------- | -------------------------------------------- |
| Paragraph              | テキスト（Markdown改行付き）                 |
| Heading 1 / 2 / 3      | `#` / `##` / `###`                           |
| Bulleted list item     | `- `                                         |
| Numbered list item     | `1.` `2.` ...（連番自動計算）                |
| To do                  | `- [ ]` / `- [x]`                            |
| Toggle                 | `<details>` / `<summary>`                    |
| Quote                  | `>`                                          |
| Callout                | `>`                                          |
| Code                   | コードフェンス（言語指定付き）               |
| Equation               | `$$` ブロック数式                            |
| Divider                | `---`                                        |
| Table                  | Markdownテーブル                             |
| Column list            | 左から右に並べて出力                         |
| Image                  | `![]()` （Notionホスト画像はローカル保存）   |
| File / PDF             | リンク（Notionホストファイルはローカル保存） |
| Bookmark               | リンク                                       |
| Embed / Link Preview   | URL直接出力（Zennがリンクカードとして処理）  |
| Video                  | URL直接出力（ZennがYouTubeを自動埋め込み）   |
| Synced block           | 内部ブロックをそのまま出力                   |
| Breadcrumb             | 出力なし                                     |
| Table of contents      | 出力なし                                     |

## セットアップ

### 1. Notion の準備

1. [Notion Integrations](https://www.notion.so/my-integrations) でインテグレーションを作成し、APIトークンを取得します。
2. エクスポート対象のデータベースにインテグレーションを接続します。
3. データベースに以下のプロパティを追加します。

| プロパティ名  | 種類           | 用途                                              |
| ------------- | -------------- | ------------------------------------------------- |
| `PublishedAt` | 日時           | 公開日時（未来日時の場合はスキップ）              |
| `Slug`        | テキスト       | 出力ディレクトリ名（未設定時はタイトルを使用）    |
| `Title`       | タイトル       | 記事タイトル                                      |
| `Type`        | セレクト       | 記事タイプ（例: `Tech`, `Idea`）               |
| `Tags`        | マルチセレクト | タグ一覧                                          |
| `PublicStatus`| セレクト       | `Unpublished`（非公開） / `Queued`（公開待ち）/ `Published`（公開済み）|
| `Description` | テキスト       | 記事の説明文                                      |
| `_SystemCrawledAt`   | 日時           | エクスポート日時（ツールが自動更新）              |

### 2. GitHub Secrets の設定

リポジトリの Settings > Secrets and variables > Actions に以下を追加します。

| シークレット名         | 値                                     |
| ---------------------- | -------------------------------------- |
| `NOTION_AUTH_TOKEN`    | NotionのAPIトークン                    |
| `NOTION_DATABASE_ID`   | エクスポート対象のデータベースID       |

### 3. GitHub Actions ワークフローの設定

```yaml
name: Export Notion to Markdown

on:
  workflow_dispatch:
  schedule:
    - cron: '0 0 * * *'  # 毎日9時（日本時間）に実行

permissions:
  contents: write  # エクスポート結果を push するために必要

concurrency:
  group: notion-export  # 同時実行による push の競合を防ぐ
  cancel-in-progress: false

jobs:
  export:
    runs-on: ubuntu-latest
    steps:
      - name: Checkout
        uses: actions/checkout@v7

      - name: Export Notion pages
        id: notion-export
        uses: rendya2501/notion-md-converter@v1.1.0
        with:
          notion_auth_token: ${{ secrets.NOTION_AUTH_TOKEN }}
          notion_database_id: ${{ secrets.NOTION_DATABASE_ID }}
          output_directory_path_template: "articles/{{ publish | date.to_string '%Y' }}/{{ publish | date.to_string '%m' }}/{{ slug }}"

      - name: Commit and push
        # 一部のページが失敗しても、成功した分はコミットする
        if: ${{ !cancelled() && steps.notion-export.outputs.exported_count > 0 }}
        run: |
          git config user.name "github-actions[bot]"
          git config user.email "github-actions[bot]@users.noreply.github.com"
          git add .
          git diff --cached --quiet || git commit -m "chore: export notion pages"
          git pull --rebase
          git push
```

### 失敗したときの動き

- 1ページの変換に失敗しても、残りのページの処理は続けます。
- 失敗したページが1件でもあると、エクスポートのステップは失敗（赤）になります。
- 失敗したページはNotion側が `Queued` のまま残るので、次回の実行でもう一度処理されます。
- 成功したページは書き出し済みなので、コミットのステップには `!cancelled()` を付けます。エクスポートが失敗しても、成功した分はコミットされます。
- `git push` に失敗した場合、Notion側は `Published` になっていますが、リポジトリには入っていません。Notionで該当ページを `Queued` に戻して、再実行してください。

## 入力パラメータ

| パラメータ名                      | 必須 | デフォルト値                                          | 説明                            |
| --------------------------------- | ---- | ----------------------------------------------------- | ------------------------------- |
| `notion_auth_token`               | ✅   | -                                                     | Notion APIの認証トークン        |
| `notion_database_id`              | ✅   | -                                                     | エクスポート対象のデータベースID |
| `output_directory_path_template`  | -    | `output/{{publish\|date.to_string('%Y/%m')}}/{{slug}}` | 出力ディレクトリのパステンプレート |

### output_directory_path_template の書き方

`{{ }}`で変数を埋め込みます。日付書式は %Y %y %m %d %H %M %S に対応しています。

```txt
利用可能な変数:
  publish  - 公開日時（日付書式の指定が必須）
  title    - 記事タイトル
  slug     - スラグ（未設定時はtitleが使用される）

使用例:
  articles/{{ publish | date.to_string '%Y' }}/{{ publish | date.to_string '%m' }}/{{ slug }}
  → articles/2024/03/my-post
```

`title` と `slug` に含まれる `/ \ : * ? " < > |` や制御文字は `-` に置き換えられます。
前後の空白と末尾の `.` は取り除かれ、Windowsの予約名（`con` など）には先頭に `_` が付きます。
通常のスラグ（英数字・`-`・`_`）は変わりません。使える文字が残らない場合（空のタイトルなど）は、そのページはエクスポートされず、失敗として扱われます。

## 出力

| アウトプット名   | 説明                         |
| ---------------- | ---------------------------- |
| `exported_count` | 書き出したページ数（一部のページが失敗した場合も出力されます） |

エクスポートされた各ページは `{output_directory}/index.md` として書き出されます。

## 開発

### 必要環境

- .NET 10.0 SDK

### セットアップ

```bash
git clone https://github.com/rendya2501/notion-md-converter.git
cd notion-md-converter
dotnet restore
```

### ユニットテスト

```bash
dotnet test --filter "FullyQualifiedName~.Tests.Unit."
```

### 統合テスト

統合テストはNotionのAPIを実際に叩くため、User Secretsの設定が必要です。
`ExportPagesAsync_FullFlow_CreatesMarkdownFiles` はNotionのページを更新するので、テスト用のデータベースを指定してください。

```bash
dotnet user-secrets set "Notion:AuthToken" "secret_xxx" --project tests
dotnet user-secrets set "Notion:DatabaseId" "xxx" --project tests
dotnet test --filter "FullyQualifiedName~.Tests.Integration."
```

## ライセンス

MIT

## 参考

| リポジトリ / サイト | 参考にした点 |
| --- | --- |
| [yucchiy/blog.yucchiy.com](https://github.com/yucchiy/blog.yucchiy.com) | Notionを記事管理に使う実例 |
| [salvage0707/notion-md-converter](https://github.com/salvage0707/notion-md-converter) | 類似ツールの実装アプローチ |
| [nmc-demo.malvageee.com](https://nmc-demo.malvageee.com/) | 上記のデモサイト |
