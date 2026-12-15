using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public class CPHInline
{
    private const string ApiKey = "YOUR_MCP_API_KEY";
    private const string Url = "https://mcp.arctracker.io/mcp";
    private const bool UpdateTwitchTitle = true;

    // Your currently confirmed level. Prevent stale level 1 overwriting
    // the title. Lower this if you intentionally reset your Raider.
    private const int MinimumExpectedLevel = 16;

    private const string TitleTemplate =
        "ARC Raiders | Raider Level {level} | " +
        "!spawn !chicken !facts !Gambit !Gameinfo " +
        "!glitch !matrix !sus !Tiktok !topgames !lurk !unlurk";

    private string sessionId;
    private string protocolVersion;

    public bool Execute()
    {
        CPH.SetGlobalVar("arcProfileOk", false, true);
        sessionId = null;
        protocolVersion = "2025-03-26";

        if (string.IsNullOrWhiteSpace(ApiKey) ||
            ApiKey == "YOUR_MCP_API_KEY")
        {
            CPH.LogError("ARC MCP: Enter your MCP API key.");
            return false;
        }

        try
        {
            using (var client = new HttpClient(new HttpClientHandler
            {
                AllowAutoRedirect = false
            }))
            {
                client.Timeout = TimeSpan.FromSeconds(20);

                JObject init = Send(client, JObject.Parse(
                    @"{
                        'jsonrpc':'2.0','id':1,'method':'initialize',
                        'params':{
                            'protocolVersion':'2025-03-26',
                            'capabilities':{},
                            'clientInfo':{
                                'name':'Matrixite StreamerBot',
                                'version':'1.1'
                            }
                        }
                    }"));

                protocolVersion =
                    (string)init["result"]?["protocolVersion"]
                    ?? protocolVersion;

                Send(client, JObject.Parse(
                    @"{
                        'jsonrpc':'2.0',
                        'method':'notifications/initialized'
                    }"));

                JObject reply = Send(client, JObject.Parse(
                    @"{
                        'jsonrpc':'2.0','id':2,
                        'method':'tools/call',
                        'params':{
                            'name':'get_my_progress',
                            'arguments':{'section':'player'}
                        }
                    }"));

                JObject result = reply["result"] as JObject;
                if (result == null ||
                    (bool?)result["isError"] == true)
                {
                    CPH.LogError("ARC MCP: Progress tool failed.");
                    return false;
                }

                // MCP can return structured JSON or JSON inside a text block.
                var payloads = new List<JToken>();
                if (result["structuredContent"] != null)
                    payloads.Add(result["structuredContent"]);

                JArray content = result["content"] as JArray;
                if (content != null)
                {
                    foreach (JToken part in content)
                    {
                        if ((string)part["type"] != "text")
                            continue;

                        string raw = (string)part["text"];
                        if (string.IsNullOrWhiteSpace(raw))
                            continue;

                        try { payloads.Add(JToken.Parse(raw)); }
                        catch (JsonException)
                        {
                            CPH.LogInfo("ARC MCP: Player text response: " +
                                raw.Replace(ApiKey, "[redacted]"));
                        }
                    }
                }

                // Only accept explicitly named player level fields, not
                // skill levels, XP or arbitrary numbers.
                var levels = new HashSet<int>();
                bool manual = false;

                foreach (JToken payload in payloads)
                {
                    CPH.LogInfo("ARC MCP: Player response: " +
                        payload.ToString(Formatting.None)
                            .Replace(ApiKey, "[redacted]"));

                    foreach (string path in new string[]
                    {
                        "playerLevel", "level",
                        "player.playerLevel", "player.level",
                        "data.playerLevel", "data.level",
                        "data.player.playerLevel", "data.player.level",
                        "progress.playerLevel", "progress.player.level",
                        "progress.player.playerLevel",
                        "playerProgress.playerLevel",
                        "playerProgress.level"
                    })
                    {
                        JToken node = payload.SelectToken(path);
                        if (node == null) continue;

                        JToken value = node;
                        string origin = null;

                        if (node is JObject)
                        {
                            value = node["value"] ?? node["level"];
                            origin = (string)node["origin"];
                        }

                        JObject parent = (node.Parent as JProperty)?.Parent as JObject;

                        if (origin == null && parent != null)
                            origin = (string)parent["origin"];

                        int level;
                        if (value == null ||
                            (value.Type != JTokenType.Integer &&
                             value.Type != JTokenType.String) ||
                            !int.TryParse(value.ToString(), out level) ||
                            level < 1)
                            continue;

                        CPH.LogInfo("ARC MCP: Level candidate " + path +
                            " = " + level + " | origin: " +
                            (origin ?? "not supplied"));

                        if (string.Equals(origin, "manual",
                            StringComparison.OrdinalIgnoreCase))
                            manual = true;

                        levels.Add(level);
                    }
                }

                if (manual || levels.Count != 1)
                {
                    CPH.LogError("ARC MCP: No unambiguous non-manual " +
                        "player level. Twitch title unchanged.");
                    return false;
                }

                int raiderLevel = 0;
                foreach (int n in levels) raiderLevel = n;

                if (raiderLevel < MinimumExpectedLevel)
                {
                    CPH.LogError("ARC MCP: Level " + raiderLevel +
                        " is below the confirmed minimum. Title unchanged.");
                    return false;
                }

                CPH.SetGlobalVar("arcLevel", raiderLevel, true);
                CPH.SetGlobalVar("arcProfileLevel", raiderLevel, true);
                CPH.SetGlobalVar("arcLastUpdated",
                    DateTime.UtcNow.ToString("o"), true);
                CPH.SetGlobalVar("arcProfileOk", true, true);

                CPH.LogInfo("ARC MCP: Raider Level = " + raiderLevel);

                if (!UpdateTwitchTitle) return true;

                bool success = CPH.SetChannelTitle(
                    TitleTemplate.Replace("{level}", raiderLevel.ToString()));

                CPH.LogInfo("ARC MCP: Twitch title updated: " + success);
                return success;
            }
        }
        catch (Exception ex)
        {
            CPH.LogError("ARC MCP Error: " +
                ex.GetType().Name);
            return false;
        }
    }

    private JObject Send(HttpClient client, JObject payload)
    {
        using (var request = new HttpRequestMessage(HttpMethod.Post, Url))
        {
            request.Headers.Authorization =
                new AuthenticationHeaderValue("Bearer", ApiKey);
            request.Headers.Accept.ParseAdd("application/json");
            request.Headers.Accept.ParseAdd("text/event-stream");

            if ((string)payload["method"] != "initialize")
                request.Headers.Add("MCP-Protocol-Version", protocolVersion);

            if (!string.IsNullOrEmpty(sessionId))
                request.Headers.Add("Mcp-Session-Id", sessionId);

            request.Content = new StringContent(
                payload.ToString(Formatting.None),
                Encoding.UTF8, "application/json");

            using (var response = client.SendAsync(request)
                .GetAwaiter().GetResult())
            {
                CPH.LogInfo("ARC MCP HTTP: " + (int)response.StatusCode);
                if (!response.IsSuccessStatusCode)
                    throw new InvalidOperationException("MCP HTTP failure");

                IEnumerable<string> values;
                if (response.Headers.TryGetValues("Mcp-Session-Id", out values))
                    foreach (string value in values) sessionId = value;

                if (payload["id"] == null) return null;

                string body = response.Content.ReadAsStringAsync()
                    .GetAwaiter().GetResult().Trim();

                JObject message = null;
                if (body.StartsWith("{"))
                    message = JObject.Parse(body);
                else
                {
                    foreach (string line in body.Split('\n'))
                    {
                        if (!line.StartsWith("data:")) continue;
                        string json = line.Substring(5).Trim();
                        if (!json.StartsWith("{")) continue;
                        JObject item = JObject.Parse(json);
                        if (JToken.DeepEquals(item["id"], payload["id"]))
                        {
                            message = item;
                            break;
                        }
                    }
                }

                if (message == null || message["error"] != null ||
                    !JToken.DeepEquals(message["id"], payload["id"]))
                    throw new InvalidOperationException("Invalid MCP reply");

                return message;
            }
        }
    }
}