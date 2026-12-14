using Newtonsoft.Json;
using Notion.Client;

namespace NotionMarkdownConverter.Tests.Unit;

/// <summary>
/// Notion.Net が API のレスポンスを読み込めることを確認します。
/// ライブラリの更新で読み込めなくなった場合に、CI で気づくためのテストです。
/// </summary>
public class NotionDeserializationTests
{
    [Theory]
    [InlineData("""{"type":"emoji","emoji":"📝"}""")]
    [InlineData("""{"type":"external","external":{"url":"https://example.com/icon.png"}}""")]
    [InlineData("""{"type":"file","file":{"url":"https://example.com/icon.png","expiry_time":"2026-01-01T00:00:00Z"}}""")]
    public void Page_WithIcon_CanBeDeserialized(string icon)
    {
        var json = $$"""{"object":"page","id":"page-id","icon":{{icon}}}""";

        var page = JsonConvert.DeserializeObject<Page>(json);

        Assert.NotNull(page?.Icon);
    }
}
