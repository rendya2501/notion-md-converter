using Microsoft.Extensions.Options;
using NotionMarkdownConverter.Configuration;
using NotionMarkdownConverter.Shared.Models;
using NotionMarkdownConverter.Transform;

namespace NotionMarkdownConverter.Tests.Unit;

/// <summary>
/// OutputPathBuilder のユニットテスト。
/// </summary>
public class OutputPathBuilderTests
{
    private OutputPathBuilder MakeSut(string template) =>
        new(Options.Create(new NotionExportOptions
        {
            OutputDirectoryPathTemplate = template
        }));

    // ── 例外 ──────────────────────────────────────────────────────────

    [Fact]
    public void Build_NullPublishedDateTime_ThrowsInvalidOperationException()
    {
        var sut = MakeSut("{{slug}}");
        var page = new PageProperty { Slug = "test", PublishedDateTime = null };

        Assert.Throws<InvalidOperationException>(() => sut.Build(page));
    }

    [Fact]
    public void Build_NullPublishedDateTime_ExceptionMessageContainsPageId()
    {
        var sut = MakeSut("{{slug}}");
        var page = new PageProperty { PageId = "page-99", Slug = "test", PublishedDateTime = null };

        var ex = Assert.Throws<InvalidOperationException>(() => sut.Build(page));
        Assert.Contains("page-99", ex.Message);
    }

    // ── スラグ ────────────────────────────────────────────────────────

    [Fact]
    public void Build_SlugTemplate_PathEndsWithSlug()
    {
        var sut = MakeSut("output/{{slug}}");
        var page = new PageProperty { Slug = "my-post", PublishedDateTime = DateTime.Now };

        var result = sut.Build(page);

        Assert.EndsWith("my-post", result.TrimEnd(Path.DirectorySeparatorChar, '/'));
    }

    [Fact]
    public void Build_EmptySlug_FallsBackToTitle()
    {
        var sut = MakeSut("output/{{slug}}");
        var page = new PageProperty
        {
            Slug = string.Empty,
            Title = "タイトルフォールバック",
            PublishedDateTime = DateTime.Now
        };

        var result = sut.Build(page);

        Assert.Contains("タイトルフォールバック", result);
    }

    // ── 日付テンプレート ──────────────────────────────────────────────

    [Fact]
    public void Build_DateTemplate_ExpandsYear()
    {
        var sut = MakeSut("output/{{ publish | date.to_string '%Y' }}/{{slug}}");
        var page = new PageProperty
        {
            Slug = "post",
            PublishedDateTime = new DateTime(2024, 6, 15)
        };

        var result = sut.Build(page);

        Assert.Contains("2024", result);
    }

    [Fact]
    public void Build_DateTemplate_ExpandsMonth()
    {
        var sut = MakeSut("output/{{ publish | date.to_string '%Y/%m' }}/{{slug}}");
        var page = new PageProperty
        {
            Slug = "post",
            PublishedDateTime = new DateTime(2024, 3, 1)
        };

        var result = sut.Build(page);

        Assert.Matches(@".*2024[/\\]03.*", result);
    }

    // ── タイトルテンプレート ──────────────────────────────────────────

    [Fact]
    public void Build_TitleTemplate_ExpandsTitle()
    {
        var sut = MakeSut("output/{{title}}");
        var page = new PageProperty
        {
            Title = "My Article",
            PublishedDateTime = DateTime.Now
        };

        var result = sut.Build(page);

        Assert.Contains("My Article", result);
    }

    // ── テンプレート記法 ──────────────────────────────────────────────

    [Theory]
    [InlineData("{{publish|date.to_string('%Y/%m')}}/{{slug}}", "2024/03/post")]
    [InlineData("{{ publish | date.to_string \"%y-%m-%d\" }}", "24-03-05")]
    [InlineData("{{ publish | date.to_string '%H%M%S' }}", "070809")]
    public void Build_SupportedSyntax_ExpandsExactly(string template, string expected)
    {
        var sut = MakeSut(template);
        var page = new PageProperty
        {
            Slug = "post",
            PublishedDateTime = new DateTime(2024, 3, 5, 7, 8, 9)
        };

        Assert.Equal(expected, sut.Build(page));
    }

    [Theory]
    [InlineData("{{ slugg }}")]
    [InlineData("{{ publish }}")]
    [InlineData("{{ publish | date.to_string '%B' }}")]
    [InlineData("output/{{slug}")]
    public void Build_UnsupportedSyntax_ThrowsInvalidOperationException(string template)
    {
        var sut = MakeSut(template);
        var page = new PageProperty { Slug = "post", PublishedDateTime = DateTime.Now };

        Assert.Throws<InvalidOperationException>(() => sut.Build(page));
    }

    // ── ディレクトリ名の安全化 ────────────────────────────────────────

    [Theory]
    [InlineData("CI/CD入門", "out/CI-CD入門")]
    [InlineData("a\\b", "out/a-b")]
    [InlineData("Why C#?: a *test*", "out/Why C#-- a -test-")]
    [InlineData("\"quoted\" <tag> | pipe", "out/-quoted- -tag- - pipe")]
    [InlineData("line1\nline2", "out/line1-line2")]
    public void Build_UnsafeCharsInTitle_AreReplacedWithHyphen(string title, string expected)
    {
        var sut = MakeSut("out/{{title}}");
        var page = new PageProperty { Title = title, PublishedDateTime = DateTime.Now };

        Assert.Equal(expected, sut.Build(page));
    }

    [Fact]
    public void Build_EmptySlugAndTitleWithSlash_DoesNotCreateNestedDirectory()
    {
        var sut = MakeSut("out/{{slug}}");
        var page = new PageProperty { Slug = string.Empty, Title = "CI/CD", PublishedDateTime = DateTime.Now };

        Assert.Equal("out/CI-CD", sut.Build(page));
    }

    [Fact]
    public void Build_SlugWithPathTraversal_StaysInsideTemplateDirectory()
    {
        var sut = MakeSut("out/{{slug}}");
        var page = new PageProperty { Slug = "../../outside", PublishedDateTime = DateTime.Now };

        Assert.Equal("out/..-..-outside", sut.Build(page));
    }

    [Theory]
    [InlineData("my-post")]
    [InlineData("my--post_2024")]
    [InlineData("日本語のスラグ")]
    [InlineData("v1.2.3")]
    [InlineData("console")]
    [InlineData("communication")]
    public void Build_ValidSlug_IsNotChanged(string slug)
    {
        var sut = MakeSut("out/{{slug}}");
        var page = new PageProperty { Slug = slug, PublishedDateTime = DateTime.Now };

        Assert.Equal("out/" + slug, sut.Build(page));
    }

    [Theory]
    [InlineData("post. ", "post")]
    [InlineData("  spaced  ", "spaced")]
    [InlineData("dots...", "dots")]
    public void Build_TrailingDotsAndSpaces_AreTrimmed(string slug, string expected)
    {
        var sut = MakeSut("out/{{slug}}");
        var page = new PageProperty { Slug = slug, PublishedDateTime = DateTime.Now };

        Assert.Equal("out/" + expected, sut.Build(page));
    }

    [Theory]
    [InlineData("con", "_con")]
    [InlineData("NUL", "_NUL")]
    [InlineData("com1.txt", "_com1.txt")]
    [InlineData("LPT9", "_LPT9")]
    public void Build_WindowsReservedName_GetsPrefix(string slug, string expected)
    {
        var sut = MakeSut("out/{{slug}}");
        var page = new PageProperty { Slug = slug, PublishedDateTime = DateTime.Now };

        Assert.Equal("out/" + expected, sut.Build(page));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("...")]
    public void Build_NoUsableCharacters_ThrowsWithPageId(string value)
    {
        var sut = MakeSut("out/{{slug}}");
        var page = new PageProperty
        {
            PageId = "page-77",
            Slug = value,
            Title = value,
            PublishedDateTime = DateTime.Now
        };

        var ex = Assert.Throws<InvalidOperationException>(() => sut.Build(page));
        Assert.Contains("page-77", ex.Message);
    }

    [Fact]
    public void Build_TemplateSeparators_AreNotSanitized()
    {
        var sut = MakeSut("articles/{{ publish | date.to_string '%Y/%m' }}/{{slug}}");
        var page = new PageProperty { Slug = "post", PublishedDateTime = new DateTime(2024, 3, 5) };

        Assert.Equal("articles/2024/03/post", sut.Build(page));
    }

    // ── 一貫性 ────────────────────────────────────────────────────────

    [Fact]
    public void Build_SameInput_ReturnsSamePath()
    {
        var sut = MakeSut("output/{{ publish | date.to_string '%Y/%m' }}/{{slug}}");
        var page = new PageProperty
        {
            Slug = "my-post",
            PublishedDateTime = new DateTime(2024, 3, 15)
        };

        var result1 = sut.Build(page);
        var result2 = sut.Build(page);

        Assert.Equal(result1, result2);
    }
}
