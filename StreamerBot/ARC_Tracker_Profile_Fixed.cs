using System;
using System.Net.Http;
using System.Net.Http.Headers;
using Newtonsoft.Json.Linq;

public class CPHInline
{
    // Paste your own keys locally. Never share an export containing your keys.
    private const string AppKey = "YOUR_APP_KEY";
    private const string UserKey = "YOUR_USER_KEY";

    // Twitch title updates enabled; OBS and chat remain optional.
    private static readonly bool UpdateTwitchTitle = true;
    private static readonly bool UpdateOBS = false;
    private static readonly bool SendChatMessage = false;

    private const string OBSScene = "Gameplay";
    private const string OBSSource = "ARC Raider Level";
    private const string TitleTemplate = "ARC Raiders | Raider Level {level} | !spawn !chicken !facts !Gambit !Gameinfo !glitch !matrix !sus !Tiktok !topgames !lurk !unlurk";

    private static readonly HttpClient client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(15)
    };

    public bool Execute()
    {
        CPH.SetGlobalVar("arcProfileOk", false, true);
        try
        {
            if (!AppKey.StartsWith("arc_k1_", StringComparison.Ordinal) ||
                !UserKey.StartsWith("arc_u1_", StringComparison.Ordinal))
            {
                CPH.LogError("ARC Tracker: Enter your app and user API keys first.");
                return false;
            }

            using (var request = new HttpRequestMessage(HttpMethod.Get,
                "https://arctracker.io/api/v2/user/profile"))
            {
                request.Headers.Add("X-App-Key", AppKey);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", UserKey);
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                using (var response = client.SendAsync(request).GetAwaiter().GetResult())
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        int status = (int)response.StatusCode;
                        string hint = status == 401 ? "Check both API keys." :
                            status == 403 ? "Check profile:read permission and app status." :
                            status == 429 ? "Rate limited; wait before retrying." : "Check API availability.";
                        CPH.LogError("ARC Tracker HTTP " + status + ": " + hint);
                        return false;
                    }

                    JObject root = JObject.Parse(response.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                    JObject data = root["data"] as JObject;
                    if (data == null)
                    {
                        CPH.LogError("ARC Tracker: Missing profile data object.");
                        return false;
                    }
                    int level;
                    JToken levelToken = data["playerLevel"];
                    if (levelToken == null || !int.TryParse(levelToken.ToString(), out level) || level < 1)
                    {
                        CPH.LogError("ARC Tracker: No valid playerLevel. Available field names:");
                        foreach (JProperty field in data.Properties()) CPH.LogInfo("ARC Tracker field: " + field.Name);
                        return false;
                    }

                    string username = (string)data["username"] ?? "Matrixite";
                    CPH.SetGlobalVar("arcLevel", level, true);
                    CPH.SetGlobalVar("arcProfileLevel", level, true);
                    CPH.SetGlobalVar("arcUsername", username, true);
                    CPH.SetGlobalVar("arcLastUpdated", DateTime.UtcNow.ToString("o"), true);
                    CPH.SetGlobalVar("arcProfileOk", true, true);
                    CPH.LogInfo("ARC Tracker: " + username + " | Profile Level: " + level + " (verify against game)");

                    if (UpdateTwitchTitle)
                    {
                        bool success = CPH.SetChannelTitle(TitleTemplate.Replace("{level}", level.ToString()));
                        CPH.LogInfo("ARC Tracker: Twitch title updated: " + success);
                    }
                    if (UpdateOBS)
                        CPH.ObsSetGdiText(OBSScene, OBSSource, "RAIDER LEVEL: " + level);
                    if (SendChatMessage)
                        CPH.SendMessage("Matrixite's ARC Tracker profile level is " + level + "!");
                    return true;
                }
            }
        }
        catch (Exception ex)
        {
            // Do not log request headers or credentials.
            CPH.LogError("ARC Tracker: " + ex.GetType().Name);
            return false;
        }
    }
}