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
    private string sessionId;
    private string protocolVersion = "2025-03-26";
    public bool Execute()
    {
        if (string.IsNullOrWhiteSpace(ApiKey) || ApiKey == "YOUR_MCP_API_KEY")
        { CPH.LogError("ARC WEAPON: Enter your MCP key."); return false; }
        sessionId = null;
        protocolVersion = "2025-03-26";
        try
        {
            using (var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }))
            {
                client.Timeout = TimeSpan.FromSeconds(20);
                var init = Send(client, JObject.Parse(@"{'jsonrpc':'2.0','id':1,'method':'initialize','params':{'protocolVersion':'2025-03-26','capabilities':{},'clientInfo':{'name':'Matrixite Weapon Overlay','version':'1.0'}}}"));
                protocolVersion = (string)init["result"]?["protocolVersion"] ?? protocolVersion;
                Send(client, JObject.Parse(@"{'jsonrpc':'2.0','method':'notifications/initialized'}"));
                var reply = Send(client, JObject.Parse(@"{'jsonrpc':'2.0','id':2,'method':'tools/call','params':{'name':'get_my_inventory','arguments':{'limit':1,'language':'en'}}}"));
                var result = reply["result"] as JObject;
                if (result == null || (bool?)result["isError"] == true)
                    throw new InvalidOperationException("Inventory tool failed. Check MCP inventory permission.");
                JObject body = result["structuredContent"] as JObject;
                JToken loadout = FindLoadout(body);
                if (loadout == null && result["content"] is JArray)
                {
                    foreach (JToken part in (JArray)result["content"])
                    {
                        if ((string)part["type"] != "text") continue;
                        try
                        {
                            var parsed = JObject.Parse((string)part["text"] ?? "");
                            body = parsed;
                            loadout = FindLoadout(body);
                            if (loadout != null) break;
                        }
                        catch (JsonException) { }
                    }
                }
                if (loadout == null || loadout.Type == JTokenType.Null)
                {
                    CPH.LogInfo("ARC WEAPON: No loadout returned. Response keys: " + Keys(body));
                    Emit(new JObject { ["error"] = "No loadout available · check ARC Tracker sync" });
                    return false;
                }
                // Log ONLY the loadout, not the stash, token or full response.
                CPH.LogInfo("ARC WEAPON LOADOUT: " + loadout.ToString(Formatting.None));
                JToken ageToken = body["source"]?["lastGameReading"]?["age"] ?? body["age"] ?? body["inventory"]?["age"];
                string age = ageToken != null && ageToken.Type == JTokenType.String ? (string)ageToken : null;
                Emit(new JObject { ["loadout"] = loadout.DeepClone(), ["age"] = age == null ? JValue.CreateNull() : new JValue(age) });
                return true;
            }
        }
        catch (Exception ex)
        {
            CPH.LogError("ARC WEAPON: " + ex.GetType().Name + " - " + ex.Message.Replace(ApiKey, "[redacted]"));
            try { Emit(new JObject { ["error"] = "Loadout refresh failed · check Streamer.bot log" }); } catch { }
            return false;
        }
    }
    private JToken FindLoadout(JObject body)
    {
        if (body == null) return null;
        JToken token = body["loadout"] ?? body["inventory"]?["loadout"] ?? body["data"]?["loadout"];
        return token != null && token.Type != JTokenType.Null ? token : null;
    }
    private string Keys(JObject body)
    {
        if (body == null) return "none";
        var names = new List<string>();
        foreach (var p in body.Properties()) names.Add(p.Name);
        return string.Join(", ", names);
    }
    private void Emit(JObject data)
    {
        var request = new JObject { ["vendorName"] = "obs-browser", ["requestType"] = "emit_event", ["requestData"] = new JObject { ["event_name"] = "matrixiteArcWeapons", ["event_data"] = data } };
        string reply = CPH.ObsSendRaw("CallVendorRequest", request.ToString(Formatting.None), 0);
        CPH.LogInfo("ARC WEAPON OBS: " + (reply ?? "(none)"));
    }
    private JObject Send(HttpClient client, JObject payload)
    {
        using (var request = new HttpRequestMessage(HttpMethod.Post, Url))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);
            request.Headers.Accept.ParseAdd("application/json");
            request.Headers.Accept.ParseAdd("text/event-stream");
            if ((string)payload["method"] != "initialize") request.Headers.Add("MCP-Protocol-Version", protocolVersion);
            if (!string.IsNullOrEmpty(sessionId)) request.Headers.Add("Mcp-Session-Id", sessionId);
            request.Content = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json");
            using (var response = client.SendAsync(request).GetAwaiter().GetResult())
            {
                CPH.LogInfo("ARC WEAPON HTTP: " + (int)response.StatusCode);
                if (!response.IsSuccessStatusCode) throw new InvalidOperationException("MCP HTTP failure: " + (int)response.StatusCode);
                IEnumerable<string> values;
                if (response.Headers.TryGetValues("Mcp-Session-Id", out values)) foreach (string value in values) sessionId = value;
                if (payload["id"] == null) return null;
                string body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult().Trim();
                JObject message = null;
                if (body.StartsWith("{")) message = JObject.Parse(body);
                else foreach (string line in body.Split('\n'))
                {
                    if (!line.StartsWith("data:")) continue;
                    string json = line.Substring(5).Trim();
                    if (!json.StartsWith("{")) continue;
                    JObject item = JObject.Parse(json);
                    if (JToken.DeepEquals(item["id"], payload["id"])) { message = item; break; }
                }
                if (message == null || message["error"] != null || !JToken.DeepEquals(message["id"], payload["id"])) throw new InvalidOperationException("Invalid MCP reply.");
                return message;
            }
        }
    }
}