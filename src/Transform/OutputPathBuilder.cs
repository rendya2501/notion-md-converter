using Microsoft.Extensions.Options;
using NotionMarkdownConverter.Configuration;
using NotionMarkdownConverter.Shared.Models;
using System.Globalization;
using System.Text.RegularExpressions;

namespace NotionMarkdownConverter.Transform;

/// <summary>
/// ページプロパティをもとに出力ディレクトリのパスを組み立てます。
/// テンプレートの展開のみを担い、ディレクトリ作成は行いません。
/// </summary>
/// <remarks>
/// 対応する記法は次のとおりです。
/// <list type="bullet">
/// <item><c>{{ title }}</c></item>
/// <item><c>{{ slug }}</c></item>
/// <item><c>{{ publish | date.to_string '%Y/%m' }}</c></item>
/// <item><c>{{ publish | date.to_string('%Y/%m') }}</c></item>
/// </list>
/// 日付の書式指定子は %Y %y %m %d %H %M %S に対応します。
/// <para>
/// title と slug は、ディレクトリ名として安全な1階層分の文字列に変換してから埋め込みます。
/// 詳細は <see cref="ToSafePathSegment"/> を参照してください。
/// </para>
/// </remarks>
public partial class OutputPathBuilder(IOptions<NotionExportOptions> _config)
{
    /// <summary>
    /// ページプロパティをもとに出力ディレクトリのパスを組み立てます。
    /// </summary>
    /// <param name="pageProperty">パス構築に使用するページプロパティ</param>
    /// <returns>出力ディレクトリのパス</returns>
    /// <exception cref="InvalidOperationException">
    /// <see cref="PageProperty.PublishedDateTime"/> が null の場合、
    /// テンプレートに未対応の記法が含まれる場合、
    /// または title や slug にディレクトリ名として使える文字が残らない場合にスローします。
    /// </exception>
    public string Build(PageProperty pageProperty)
    {
        if (!pageProperty.PublishedDateTime.HasValue)
        {
            throw new InvalidOperationException(
                $"公開日時が設定されていません。PageId={pageProperty.PageId}");
        }

        var publish = pageProperty.PublishedDateTime.Value;
        var slug = !string.IsNullOrEmpty(pageProperty.Slug)
            ? pageProperty.Slug
            : pageProperty.Title;

        var template = _config.Value.OutputDirectoryPathTemplate;

        // 閉じ忘れなどを、そのままディレクトリ名にしないようにします。
        if (PlaceholderPattern().Replace(template, string.Empty).Contains("{{"))
        {
            throw new InvalidOperationException($"テンプレートの {{{{ が閉じられていません: {template}");
        }

        return PlaceholderPattern().Replace(template, match =>
        {
            var expression = match.Groups["expression"].Value.Trim();

            return expression switch
            {
                "title" => ToSafePathSegment(pageProperty.Title, pageProperty.PageId),
                "slug" => ToSafePathSegment(slug, pageProperty.PageId),
                _ => FormatPublishDate(publish, expression)
            };
        });
    }

    /// <summary>
    /// タイトルやスラグを、ディレクトリ名として安全な1階層分の文字列に変換します。
    /// </summary>
    /// <remarks>
    /// 通常のスラグ（英数字・ハイフン・アンダースコアなど）は変更しないので、既存の出力先は変わりません。
    /// <list type="bullet">
    /// <item>パス区切りや Windows で使えない文字、制御文字は <c>-</c> に置き換えます。</item>
    /// <item>前後の空白と末尾の <c>.</c> を取り除きます（Windows では末尾のドットと空白が無視されるため）。</item>
    /// <item>Windows の予約名（CON、NUL、COM1 など）は、先頭に <c>_</c> を付けます。</item>
    /// </list>
    /// </remarks>
    /// <exception cref="InvalidOperationException">使える文字が1つも残らない場合にスローします。</exception>
    private static string ToSafePathSegment(string value, string pageId)
    {
        var segment = UnsafePathCharPattern()
            .Replace((value ?? string.Empty).Trim(), "-")
            .TrimEnd('.', ' ');

        if (segment.Length == 0)
        {
            throw new InvalidOperationException(
                $"ディレクトリ名に使える文字がありません。PageId={pageId}");
        }

        return ReservedNamePattern().IsMatch(segment) ? "_" + segment : segment;
    }

    /// <summary>
    /// <c>publish | date.to_string '書式'</c> 形式の式を展開します。
    /// </summary>
    private static string FormatPublishDate(DateTime publish, string expression)
    {
        var match = PublishDatePattern().Match(expression);
        if (!match.Success)
        {
            throw new InvalidOperationException($"未対応のテンプレート式です: {expression}");
        }

        return DateSpecifierPattern().Replace(match.Groups["format"].Value, specifier =>
        {
            var dotNetFormat = specifier.Value switch
            {
                "%Y" => "yyyy",
                "%y" => "yy",
                "%m" => "MM",
                "%d" => "dd",
                "%H" => "HH",
                "%M" => "mm",
                "%S" => "ss",
                _ => throw new InvalidOperationException($"未対応の日付書式です: {specifier.Value}")
            };

            return publish.ToString(dotNetFormat, CultureInfo.InvariantCulture);
        });
    }

    [GeneratedRegex(@"\{\{(?<expression>[^{}]*)\}\}")]
    private static partial Regex PlaceholderPattern();

    [GeneratedRegex("""^publish\s*\|\s*date\.to_string(?:\s*\(\s*(?<quote>['"])(?<format>[^'"]*)\k<quote>\s*\)|\s+(?<quote>['"])(?<format>[^'"]*)\k<quote>)$""")]
    private static partial Regex PublishDatePattern();

    [GeneratedRegex("%.?")]
    private static partial Regex DateSpecifierPattern();

    [GeneratedRegex("""[\\/:*?"<>|\p{Cc}]""")]
    private static partial Regex UnsafePathCharPattern();

    [GeneratedRegex("""^(?:con|prn|aux|nul|com[1-9]|lpt[1-9])(?:\..*)?$""", RegexOptions.IgnoreCase)]
    private static partial Regex ReservedNamePattern();
}
