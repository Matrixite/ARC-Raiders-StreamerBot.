using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public class CPHInline
{
    private const string ApiKey = "YOUR_MCP_API_KEY";
    private const string Url = "https://mcp.arctracker.io/mcp";
    private const bool UpdateTwitchTitle = true;
    private const int ObsConnection = 0;
    // Change to 1 after an intentional Raider reset.
    private const int MinimumExpectedLevel = 16;
    private const string TitleTemplate =
        "ARC Raiders | Raider Level {level} | " +
        "!spawn !chicken !facts !Gambit !Gameinfo " +
        "!glitch !matrix !sus !Tiktok !topgames !lurk !unlurk";
    private string sessionId;
    private string protocolVersion;

    // Same action cannot overlap itself; the common gate serialises both ARC actions.
    private static bool Acquire(Mutex gate, int milliseconds)
    {
        try { return gate.WaitOne(milliseconds); }
        catch (AbandonedMutexException) { return true; }
    }

    public bool Execute()
    {
        using (var own = new Mutex(false, @"Local\Matrixite.ARC31.Progress"))
        using (var shared = new Mutex(false, @"Local\Matrixite.ARC31.Api"))
        {
            if (!Acquire(own, 0)) { CPH.LogInfo("ARC MCP: Duplicate refresh skipped (already running)."); return true; }
            try
            {
                long now = DateTime.UtcNow.Ticks;
                long last = CPH.GetGlobalVar<long>("arc31LastProgressAttemptTicks", false);
                if (last > 0 && now >= last && now - last < TimeSpan.FromSeconds(4).Ticks)
                { CPH.LogInfo("ARC MCP: Duplicate refresh skipped (recent attempt)."); return true; }
                if (!Acquire(shared, 30000))
                { CPH.LogInfo("ARC MCP: API busy; next refresh will retry."); return false; }
                try
                {
                    CPH.SetGlobalVar("arc31LastProgressAttemptTicks", DateTime.UtcNow.Ticks, false);
                    return ExecuteCore();
                }
                finally { shared.ReleaseMutex(); }
            }
            finally { own.ReleaseMutex(); }
        }
    }

    private bool ExecuteCore()
    {
        sessionId = null;
        protocolVersion = "2025-03-26";
        if (string.IsNullOrWhiteSpace(ApiKey) || ApiKey == "YOUR_MCP_API_KEY")
        {
            CPH.LogError("ARC MCP: Enter your MCP API key.");
            return false;
        }
        try
        {
            using (var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }))
            {
                client.Timeout = TimeSpan.FromSeconds(20);
                JObject init = Send(client, JObject.Parse(@"{
                    'jsonrpc':'2.0','id':1,'method':'initialize',
                    'params':{'protocolVersion':'2025-03-26','capabilities':{},
                    'clientInfo':{'name':'Matrixite StreamerBot','version':'3.1'}}}"));
                protocolVersion = (string)init["result"]?["protocolVersion"] ?? protocolVersion;
                Send(client, JObject.Parse(@"{'jsonrpc':'2.0','method':'notifications/initialized'}"));
                JObject reply = Send(client, JObject.Parse(@"{
                    'jsonrpc':'2.0','id':2,'method':'tools/call',
                    'params':{'name':'get_my_progress','arguments':{'section':'player'}}}"));
                JObject result = reply["result"] as JObject;
                if (result == null || (bool?)result["isError"] == true)
                {
                    CPH.LogError("ARC MCP: Progress tool failed.");
                    return false;
                }
                JObject player = GetPlayer(result);
                int level;
                if (player == null || !int.TryParse((string)player["level"], out level) ||
                    level < MinimumExpectedLevel || (string)player["origin"] != "app")
                {
                    CPH.LogError("ARC MCP: No valid app-synchronised level. Title and overlay unchanged.");
                    return false;
                }
                int current, next;
                bool hasCurrent = int.TryParse((string)player["xpCurrent"], out current) && current >= 0;
                bool hasNext = int.TryParse((string)player["xpNext"], out next) && next > 0;
                JToken timeToken = player["updated"];
                DateTimeOffset syncTime;
                string updated = null;
                if (timeToken != null && timeToken.Type == JTokenType.Date)
                    updated = timeToken.Value<DateTime>().ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);
                else if (timeToken != null && DateTimeOffset.TryParse((string)timeToken,
                    CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out syncTime))
                    updated = syncTime.UtcDateTime.ToString("o", CultureInfo.InvariantCulture);
                string previousUpdated = CPH.GetGlobalVar<string>("arcGameUpdated", true);
                DateTimeOffset oldTime, newTime;
                if (DateTimeOffset.TryParse(previousUpdated, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out oldTime) &&
                    DateTimeOffset.TryParse(updated, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out newTime) && newTime < oldTime)
                { CPH.LogInfo("ARC MCP: Older game reading ignored."); return false; }
                // An incomplete reading cannot erase previously valid XP for the same level.
                if ((!hasCurrent || !hasNext) && CPH.GetGlobalVar<int>("arcLevel", true) == level &&
                    CPH.GetGlobalVar<int>("arcXpCurrent", true) >= 0 && CPH.GetGlobalVar<int>("arcXpNext", true) > 0)
                { CPH.LogInfo("ARC MCP: Incomplete XP reading; preserving last valid display."); return false; }

                CPH.SetGlobalVar("arcLevel", level, true);
                CPH.SetGlobalVar("arcProfileLevel", level, true);
                CPH.SetGlobalVar("arcXpCurrent", hasCurrent ? current : -1, true);
                CPH.SetGlobalVar("arcXpNext", hasNext ? next : -1, true);
                CPH.SetGlobalVar("arcGameUpdated", updated ?? "", true);
                CPH.SetGlobalVar("arcLastUpdated", DateTime.UtcNow.ToString("o"), true);
                CPH.SetGlobalVar("arcProfileOk", true, true);
                CPH.LogInfo("ARC MCP: Raider Level = " + level + " | Game sync: " + (updated ?? "unknown"));

                // Broadcast to OBS browser sources through the existing OBS connection.
                // No ARC Tracker key is included in the browser event.
                try
                {
                    var data = new JObject {
                        ["level"] = level,
                        ["xpCurrent"] = hasCurrent ? new JValue(current) : JValue.CreateNull(),
                        ["xpNext"] = hasNext ? new JValue(next) : JValue.CreateNull(),
                        ["updated"] = updated == null ? JValue.CreateNull() : new JValue(updated)
                    };
                    var request = new JObject {
                        ["vendorName"] = "obs-browser",
                        ["requestType"] = "emit_event",
                        ["requestData"] = new JObject {
                            ["event_name"] = "matrixiteArcProgress",
                            ["event_data"] = data
                        }
                    };
                    string obsReply = CPH.ObsSendRaw("CallVendorRequest", request.ToString(Formatting.None), ObsConnection);
                    CPH.LogInfo("ARC OBS: Vendor response: " + (obsReply ?? "(none)"));
                }
                catch (Exception ex)
                {
                    CPH.LogError("ARC OBS: " + ex.GetType().Name);
                }
                if (!UpdateTwitchTitle) return true;
                // Separate title state from fetched level: a failed title update must be retried.
                int lastTitleLevel = CPH.GetGlobalVar<int>("arc31LastTitleLevel", true);
                if (lastTitleLevel == level)
                { CPH.LogInfo("ARC MCP: Twitch title unchanged (same level)."); return true; }
                long attempt = CPH.GetGlobalVar<long>("arc31LastTitleAttemptTicks", true);
                long now = DateTime.UtcNow.Ticks;
                if (attempt > 0 && now >= attempt && now - attempt < TimeSpan.FromMinutes(2).Ticks)
                { CPH.LogInfo("ARC MCP: Twitch title retry cooldown; overlay updated."); return true; }
                CPH.SetGlobalVar("arc31LastTitleAttemptTicks", now, true);
                bool success = CPH.SetChannelTitle(TitleTemplate.Replace("{level}", level.ToString()));
                if (success) CPH.SetGlobalVar("arc31LastTitleLevel", level, true);
                CPH.LogInfo("ARC MCP: Twitch title updated: " + success);
                // The overlay read succeeded even if Twitch rejected the title.
                return true;
            }
        }
        catch (Exception ex)
        {
            CPH.LogError("ARC MCP Error: " + ex.GetType().Name + " - " + ex.Message.Replace(ApiKey, "[redacted]"));
            return false;
        }
    }

    private JObject GetPlayer(JObject result)
    {
        JObject structured = result["structuredContent"] as JObject;
        if (structured != null && structured["player"] is JObject)
            return (JObject)structured["player"];
        JArray content = result["content"] as JArray;
        if (content != null)
        {
            foreach (JToken part in content)
            {
                if ((string)part["type"] != "text") continue;
                try
                {
                    JObject body = JObject.Parse((string)part["text"] ?? "");
                    if (body["player"] is JObject) return (JObject)body["player"];
                }
                catch (JsonException) { }
            }
        }
        return null;
    }

    private JObject Send(HttpClient client, JObject payload)
    {
        using (var request = new HttpRequestMessage(HttpMethod.Post, Url))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);
            request.Headers.Accept.ParseAdd("application/json");
            request.Headers.Accept.ParseAdd("text/event-stream");
            if ((string)payload["method"] != "initialize")
                request.Headers.Add("MCP-Protocol-Version", protocolVersion);
            if (!string.IsNullOrEmpty(sessionId)) request.Headers.Add("Mcp-Session-Id", sessionId);
            request.Content = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json");
            using (var response = client.SendAsync(request).GetAwaiter().GetResult())
            {
                CPH.LogInfo("ARC MCP HTTP: " + (int)response.StatusCode);
                if (!response.IsSuccessStatusCode) throw new InvalidOperationException("MCP HTTP failure: " + (int)response.StatusCode);
                IEnumerable<string> values;
                if (response.Headers.TryGetValues("Mcp-Session-Id", out values))
                    foreach (string value in values) sessionId = value;
                if (payload["id"] == null) return null;
                string body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult().Trim();
                JObject message = null;
                if (body.StartsWith("{")) message = JObject.Parse(body);
                else
                {
                    foreach (string line in body.Split('\n'))
                    {
                        if (!line.StartsWith("data:")) continue;
                        string json = line.Substring(5).Trim();
                        if (!json.StartsWith("{")) continue;
                        JObject item = JObject.Parse(json);
                        if (JToken.DeepEquals(item["id"], payload["id"])) { message = item; break; }
                    }
                }
                if (message == null || message["error"] != null || !JToken.DeepEquals(message["id"], payload["id"]))
                    throw new InvalidOperationException("Invalid MCP reply.");
                return message;
            }
        }
    }
}
