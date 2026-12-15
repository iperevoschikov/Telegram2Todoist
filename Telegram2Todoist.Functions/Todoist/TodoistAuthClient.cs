using System.Text.Json;
using System.Web;

namespace Telegram2Todoist.Functions.Todoist;

public class TodoistAuthClient(
    IHttpClientFactory httpClientFactory,
    TodoistAuthClientSettings settings
)
{
    public const string HttpClientName = "todoist_oauth";

    public string GetAuthUrl(string state)
    {
        var uriBuilder = new UriBuilder("https://app.todoist.com/oauth/authorize");
        var query = HttpUtility.ParseQueryString(uriBuilder.Query);
        query["client_id"] = settings.ClientId;
        query["scope"] = "task:add";
        query["state"] = state;
        uriBuilder.Query = query.ToString();
        return uriBuilder.ToString();
    }

    public async Task<string> ObtainAccessToken(string code)
    {
        var clientSecret = settings.ClientSecret
            ?? throw new InvalidOperationException("Todoist OAuth client secret is unavailable");
        var client = httpClientFactory.CreateClient(HttpClientName);
        client.BaseAddress = new Uri("https://api.todoist.com/oauth/access_token");
        var response = await client.PostAsync(
            "",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["client_id"] = settings.ClientId,
                    ["client_secret"] = clientSecret,
                    ["code"] = code,
                }
            )
        );
        response.EnsureSuccessStatusCode();
        var stringResponse = await response.Content.ReadAsStringAsync();
        var tokenResponse = JsonSerializer.Deserialize<TodoistAccessTokenResponse>(stringResponse);

        if (string.IsNullOrWhiteSpace(tokenResponse?.AccessToken))
            throw new InvalidOperationException("Todoist did not return an access token");

        return tokenResponse.AccessToken;
    }
}

