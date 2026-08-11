using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using Oxide.Core;
using Oxide.Game.Rust.Cui;
using UnityEngine;

namespace Carbon.Plugins
{
    [Info("ModernKits", "OpenAI", "2.0.1")]
    [Description("Modern blue Carbon kit system with player HUD and full visual admin editor.")]
    public class ModernKits : CarbonPlugin
    {
        #region Config

        private PluginConfig config;

        private class PluginConfig
        {
            [JsonProperty("Admin permission")]
            public string AdminPermission = "modernkits.admin";

            [JsonProperty("Player command")]
            public string PlayerCommand = "kit";

            [JsonProperty("Admin command")]
            public string AdminCommand = "kitadmin";

            [JsonProperty("Show HUD")]
            public bool ShowHud = true;

            [JsonProperty("HUD update interval")]
            public float HudUpdateInterval = 1f;

            [JsonProperty("Kits per page")]
            public int KitsPerPage = 8;

            [JsonProperty("Primary blue")]
            public string PrimaryBlue = "#1688FF";

            [JsonProperty("Secondary blue")]
            public string SecondaryBlue = "#0757B8";

            [JsonProperty("Background")]
            public string Background = "#06101C";

            [JsonProperty("Panel")]
            public string Panel = "#0B1A2A";

            [JsonProperty("Card")]
            public string Card = "#10263A";

            [JsonProperty("Card hover")]
            public string CardHover = "#15334D";

            [JsonProperty("Text")]
            public string Text = "#FFFFFF";

            [JsonProperty("Muted text")]
            public string Muted = "#8295AA";

            [JsonProperty("Danger")]
            public string Danger = "#A82B3A";

            [JsonProperty("Success")]
            public string Success = "#159B72";
        }

        protected override void LoadDefaultConfig() => config = new PluginConfig();

        protected override void LoadConfig()
        {
            base.LoadConfig();
            try
            {
                config = Config.ReadObject<PluginConfig>();
            }
            catch
            {
                PrintWarning("Invalid config. Creating a new one.");
                LoadDefaultConfig();
            }

            SaveConfig();
        }

        protected override void SaveConfig() => Config.WriteObject(config, true);

        #endregion

        #region Data

        private StoredData data;

        private class StoredData
        {
            public Dictionary<string, KitData> Kits =
                new Dictionary<string, KitData>(StringComparer.OrdinalIgnoreCase);

            public Dictionary<ulong, PlayerData> Players =
                new Dictionary<ulong, PlayerData>();
        }

        private class KitData
        {
            public string Name = "New Kit";
            public string Description = "A new kit";
            public string Permission = "";
            public string ImageUrl = "";
            public string Category = "General";
            public float Cooldown = 3600;
            public int MaxUses = 0;
            public bool Enabled = true;
            public bool OneTime = false;
            public int Order = 0;
            public List<KitItem> Items = new List<KitItem>();
        }

        private class KitItem
        {
            public string ShortName = "";
            public int Amount = 1;
            public ulong Skin = 0;
            public float Condition = -1;
            public int Ammo = 0;
            public string AmmoType = "";
            public string CustomName = "";
            public string Container = "main";
            public int Slot = -1;
        }

        private class PlayerData
        {
            public Dictionary<string, double> Cooldowns =
                new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

            public Dictionary<string, int> Uses =
                new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            public HashSet<string> Claimed =
                new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public bool HudEnabled = true;
        }

        private void LoadData()
        {
            try
            {
                data = Interface.Oxide.DataFileSystem.ReadObject<StoredData>(Name);
            }
            catch
            {
                data = new StoredData();
            }

            if (data == null) data = new StoredData();
            if (data.Kits == null)
                data.Kits = new Dictionary<string, KitData>(StringComparer.OrdinalIgnoreCase);
            if (data.Players == null)
                data.Players = new Dictionary<ulong, PlayerData>();
        }

        private void SaveData() =>
            Interface.Oxide.DataFileSystem.WriteObject(Name, data);

        private PlayerData GetPlayerData(ulong id)
        {
            if (!data.Players.TryGetValue(id, out var pd))
            {
                pd = new PlayerData();
                data.Players[id] = pd;
            }

            return pd;
        }

        #endregion

        #region UI

        private const string PlayerUi = "ModernKits.Player";
        private const string HudUi = "ModernKits.Hud";
        private const string AdminUi = "ModernKits.Admin";
        private const string EditorUi = "ModernKits.Editor";
        private const string ItemUi = "ModernKits.Item";

        private string C(string hex, float alpha = 1f)
        {
            if (!UnityEngine.ColorUtility.TryParseHtmlString(hex, out var color))
                color = UnityEngine.Color.white;

            color.a = alpha;
            return $"{color.r:0.###} {color.g:0.###} {color.b:0.###} {color.a:0.###}";
        }

        private void Text(
            CuiElementContainer c, string parent, string text,
            string min, string max, int size, string color,
            TextAnchor align = TextAnchor.MiddleCenter, bool bold = false)
        {
            c.Add(new CuiLabel
            {
                Text =
                {
                    Text = text,
                    FontSize = size,
                    Color = C(color),
                    Align = align,
                    Font = bold ? "robotocondensed-bold.ttf" : "robotocondensed-regular.ttf"
                },
                RectTransform =
                    {
                    AnchorMin = min,
                    AnchorMax = max
                }
            }, parent);
        }

        private void Button(
            CuiElementContainer c, string parent, string text, string command,
            string min, string max, string color, int size = 11)
        {
            c.Add(new CuiButton
            {
                Button =
                {
                    Color = C(color),
                    Command = command ?? ""
                },
                Text =
                {
                    Text = text,
                    FontSize = size,
                    Color = C(config.Text),
                    Align = TextAnchor.MiddleCenter,
                    Font = "robotocondensed-bold.ttf"
                },
                RectTransform =
                    {
                    AnchorMin = min,
                    AnchorMax = max
                }
            }, parent);
        }

        private void Input(
            CuiElementContainer c, string parent, string command,
            string text, string min, string max, int size = 12)
        {
            c.Add(new CuiElement
            {
                Parent = parent,
                Components =
                {
                    new CuiInputFieldComponent
                    {
                        Text = text ?? "",
                        FontSize = size,
                        Color = C(config.Text),
                        Align = TextAnchor.MiddleLeft,
                        Command = command,
                        CharsLimit = 512
                    },
                    new CuiImageComponent { Color = C(config.Card) },
                    new CuiRectTransformComponent
                    {
                        AnchorMin = min,
                        AnchorMax = max
                    }
                }
            });
        }

        private void CloseAll(BasePlayer player)
        {
            CuiHelper.DestroyUi(player, PlayerUi);
            CuiHelper.DestroyUi(player, HudUi);
            CuiHelper.DestroyUi(player, AdminUi);
            CuiHelper.DestroyUi(player, EditorUi);
            CuiHelper.DestroyUi(player, ItemUi);
        }

        #endregion

        #region Lifecycle

        private void Init()
        {
            permission.RegisterPermission(config.AdminPermission, this);
            LoadData();

            foreach (var kit in data.Kits.Values)
                RegisterKitPermission(kit);
        }

        private void RegisterKitPermission(KitData kit)
        {
            if (!string.IsNullOrEmpty(kit.Permission))
                permission.RegisterPermission(kit.Permission, this);
        }

        private void OnServerInitialized()
        {
            foreach (var player in BasePlayer.activePlayerList)
                timer.Once(2f, () => ShowHud(player));
        }

        private void OnPlayerConnected(BasePlayer player)
        {
            if (config.ShowHud)
                timer.Once(4f, () => ShowHud(player));
        }

        private void Unload()
        {
            foreach (var player in BasePlayer.activePlayerList)
                CloseAll(player);

            SaveData();
        }

        #endregion

        #region Commands

        [ChatCommand("kit")]
        private void CmdKit(BasePlayer player, string command, string[] args)
        {
            ShowPlayerKits(player, 0);
        }

        [ChatCommand("kitadmin")]
        private void CmdKitAdmin(BasePlayer player, string command, string[] args)
        {
            if (!IsAdmin(player))
            {
                player.ChatMessage("<color=#1688FF>Modern Kits:</color> No permission.");
                return;
            }

            ShowAdmin(player);
        }

        [ConsoleCommand("mk.close")]
        private void ConsoleClose(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();
            if (player != null) CloseAll(player);
        }

        [ConsoleCommand("mk.player")]
        private void ConsolePlayer(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();
            if (player == null) return;

            int page = 0;
            if (arg.Args != null && arg.Args.Length > 0)
                int.TryParse(ArgString(arg, 0), out page);

            ShowPlayerKits(player, page);
        }

        [ConsoleCommand("mk.claim")]
        private void ConsoleClaim(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();
            if (player == null || arg.Args == null || arg.Args.Length == 0) return;

            ClaimKit(player, ArgString(arg, 0));
            timer.Once(0.1f, () => ShowPlayerKits(player, 0));
        }

        [ConsoleCommand("mk.hud")]
        private void ConsoleHud(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();
            if (player == null) return;

            var pd = GetPlayerData(player.userID);
            pd.HudEnabled = !pd.HudEnabled;

            if (pd.HudEnabled) ShowHud(player);
            else CuiHelper.DestroyUi(player, HudUi);

            SaveData();
        }

        [ConsoleCommand("mk.admin")]
        private void ConsoleAdmin(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();
            if (player != null && IsAdmin(player)) ShowAdmin(player);
        }

        [ConsoleCommand("mk.new")]
        private void ConsoleNew(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();
            if (player == null || !IsAdmin(player)) return;

            string name = "NewKit";
            if (arg.Args != null && arg.Args.Length > 0)
                name = CleanName(ArgJoined(arg, 0));

            if (data.Kits.ContainsKey(name))
            {
                player.ChatMessage("A kit with that name already exists.");
                return;
            }

            var kit = new KitData
            {
                Name = name,
                Description = "New kit",
                Order = data.Kits.Count,
                Cooldown = 3600
            };

            data.Kits[name] = kit;
            SaveData();
            ShowEditor(player, kit.Name);
        }

        [ConsoleCommand("mk.edit")]
        private void ConsoleEdit(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();
            if (player == null || !IsAdmin(player) || arg.Args == null || arg.Args.Length == 0)
                return;

            ShowEditor(player, ArgString(arg, 0));
        }

        [ConsoleCommand("mk.delete")]
        private void ConsoleDelete(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();
            if (player == null || !IsAdmin(player) || arg.Args == null || arg.Args.Length == 0)
                return;

            if (data.Kits.Remove(ArgString(arg, 0)))
            {
                SaveData();
                ShowAdmin(player);
            }
        }

        [ConsoleCommand("mk.capture")]
        private void ConsoleCapture(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();
            if (player == null || !IsAdmin(player) || arg.Args == null || arg.Args.Length == 0)
                return;

            if (!data.Kits.TryGetValue(ArgString(arg, 0), out var kit)) return;

            kit.Items = CaptureInventory(player);
            SaveData();
            ShowEditor(player, kit.Name);
        }

        [ConsoleCommand("mk.toggle")]
        private void ConsoleToggle(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();
            if (player == null || !IsAdmin(player) || arg.Args == null || arg.Args.Length == 0)
                return;

            if (!data.Kits.TryGetValue(ArgString(arg, 0), out var kit)) return;

            kit.Enabled = !kit.Enabled;
            SaveData();
            ShowEditor(player, kit.Name);
        }

        [ConsoleCommand("mk.onetime")]
        private void ConsoleOneTime(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();
            if (player == null || !IsAdmin(player) || arg.Args == null || arg.Args.Length == 0)
                return;

            if (!data.Kits.TryGetValue(ArgString(arg, 0), out var kit)) return;

            kit.OneTime = !kit.OneTime;
            SaveData();
            ShowEditor(player, kit.Name);
        }

        [ConsoleCommand("mk.reset")]
        private void ConsoleReset(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();
            if (player == null || !IsAdmin(player) || arg.Args == null || arg.Args.Length == 0)
                return;

            string kitName = ArgString(arg, 0);

            foreach (var pd in data.Players.Values)
            {
                pd.Cooldowns.Remove(kitName);
                pd.Uses.Remove(kitName);
                pd.Claimed.Remove(kitName);
            }

            SaveData();
            ShowEditor(player, kitName);
        }

        // Input fields send their value as an argument.
        [ConsoleCommand("mk.save_name")]
        private void SaveName(ConsoleSystem.Arg arg) => SaveField(arg, "name");

        [ConsoleCommand("mk.save_desc")]
        private void SaveDescription(ConsoleSystem.Arg arg) => SaveField(arg, "description");

        [ConsoleCommand("mk.save_permission")]
        private void SavePermission(ConsoleSystem.Arg arg) => SaveField(arg, "permission");

        [ConsoleCommand("mk.save_image")]
        private void SaveImage(ConsoleSystem.Arg arg) => SaveField(arg, "image");

        [ConsoleCommand("mk.save_category")]
        private void SaveCategory(ConsoleSystem.Arg arg) => SaveField(arg, "category");

        [ConsoleCommand("mk.save_cooldown")]
        private void SaveCooldown(ConsoleSystem.Arg arg) => SaveField(arg, "cooldown");

        [ConsoleCommand("mk.save_maxuses")]
        private void SaveMaxUses(ConsoleSystem.Arg arg) => SaveField(arg, "maxuses");

        private void SaveField(ConsoleSystem.Arg arg, string field)
        {
            var player = arg.Player();
            if (player == null || !IsAdmin(player) || arg.Args == null || arg.Args.Length < 2)
                return;

            string oldName = ArgString(arg, 0);
            string value = ArgJoined(arg, 1);

            if (!data.Kits.TryGetValue(oldName, out var kit))
                return;

            if (field == "name")
            {
                string newName = CleanName(value);

                if (string.IsNullOrEmpty(newName) || data.Kits.ContainsKey(newName))
                {
                    ShowEditor(player, oldName);
                    return;
                }

                data.Kits.Remove(oldName);
                kit.Name = newName;
                data.Kits[newName] = kit;
                SaveData();
                ShowEditor(player, newName);
                return;
            }

            switch (field)
            {
                case "description":
                    kit.Description = value;
                    break;

                case "permission":
                    kit.Permission = value.Trim().ToLowerInvariant();
                    RegisterKitPermission(kit);
                    break;

                case "image":
                    kit.ImageUrl = value.Trim();
                    break;

                case "category":
                    kit.Category = string.IsNullOrEmpty(value) ? "General" : value.Trim();
                    break;

                case "cooldown":
                    if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var cd))
                        kit.Cooldown = Mathf.Max(0, cd);
                    break;

                case "maxuses":
                    if (int.TryParse(value, out var max))
                        kit.MaxUses = Mathf.Max(0, max);
                    break;
            }

            SaveData();
            ShowEditor(player, kit.Name);
        }

        [ConsoleCommand("mk.item")]
        private void ConsoleItem(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();
            if (player == null || !IsAdmin(player) || arg.Args == null || arg.Args.Length < 2)
                return;

            if (!data.Kits.TryGetValue(ArgString(arg, 0), out var kit)) return;

            if (!int.TryParse(ArgString(arg, 1), out var index)) return;
            if (index < 0 || index >= kit.Items.Count) return;

            ShowItemEditor(player, kit.Name, index);
        }

        [ConsoleCommand("mk.itemremove")]
        private void ConsoleItemRemove(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();
            if (player == null || !IsAdmin(player) || arg.Args == null || arg.Args.Length < 2)
                return;

            if (!data.Kits.TryGetValue(ArgString(arg, 0), out var kit)) return;
            if (!int.TryParse(ArgString(arg, 1), out var index)) return;

            if (index >= 0 && index < kit.Items.Count)
                kit.Items.RemoveAt(index);

            SaveData();
            ShowEditor(player, kit.Name);
        }

        [ConsoleCommand("mk.item_amount")]
        private void ItemAmount(ConsoleSystem.Arg arg) => SaveItemField(arg, "amount");

        [ConsoleCommand("mk.item_skin")]
        private void ItemSkin(ConsoleSystem.Arg arg) => SaveItemField(arg, "skin");

        [ConsoleCommand("mk.item_condition")]
        private void ItemCondition(ConsoleSystem.Arg arg) => SaveItemField(arg, "condition");

        [ConsoleCommand("mk.item_name")]
        private void ItemName(ConsoleSystem.Arg arg) => SaveItemField(arg, "customname");

        [ConsoleCommand("mk.item_container")]
        private void ItemContainer(ConsoleSystem.Arg arg) => SaveItemField(arg, "container");

        private void SaveItemField(ConsoleSystem.Arg arg, string field)
        {
            var player = arg.Player();
            if (player == null || !IsAdmin(player) || arg.Args == null || arg.Args.Length < 3)
                return;

            if (!data.Kits.TryGetValue(ArgString(arg, 0), out var kit)) return;
            if (!int.TryParse(ArgString(arg, 1), out var index)) return;
            if (index < 0 || index >= kit.Items.Count) return;

            string value = ArgJoined(arg, 2);
            var item = kit.Items[index];

            switch (field)
            {
                case "amount":
                    if (int.TryParse(value, out var amount))
                        item.Amount = Mathf.Max(1, amount);
                    break;

                case "skin":
                    if (ulong.TryParse(value, out var skin))
                        item.Skin = skin;
                    break;

                case "condition":
                    if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var condition))
                        item.Condition = condition;
                    break;

                case "customname":
                    item.CustomName = value;
                    break;

                case "container":
                    item.Container = value.ToLowerInvariant();
                    break;
            }

            SaveData();
            ShowItemEditor(player, kit.Name, index);
        }

        #endregion

        #region Player UI

        private void ShowPlayerKits(BasePlayer player, int page)
        {
            CuiHelper.DestroyUi(player, PlayerUi);

            var kits = data.Kits.Values
                .Where(k => k.Enabled)
                .OrderBy(k => k.Order)
                .ThenBy(k => k.Name)
                .ToList();

            int perPage = Mathf.Max(1, config.KitsPerPage);
            int pages = Mathf.Max(1, (int)Math.Ceiling(kits.Count / (double)perPage));
            page = Mathf.Clamp(page, 0, pages - 1);

            var c = new CuiElementContainer();

            c.Add(new CuiPanel
            {
                Image = new CuiImageComponent { Color = C(config.Background, .98f) },
                RectTransform =
                    {
                    AnchorMin = "0 0", AnchorMax = "1 1"
                },
                CursorEnabled = true
            }, "Overlay", PlayerUi);

            c.Add(new CuiPanel
            {
                Image = new CuiImageComponent { Color = C(config.PrimaryBlue) },
                RectTransform =
                    {
                    AnchorMin = "0 .965", AnchorMax = "1 1"
                }
            }, PlayerUi);

            Text(c, PlayerUi, "KIT CENTER", ".06 .86", ".94 .94", 30, config.Text, TextAnchor.MiddleCenter, true);
            Text(c, PlayerUi, "CLAIM YOUR REWARDS", ".06 .82", ".94 .87", 11, config.Muted);

            Button(c, PlayerUi, "×", "mk.close", ".94 .90", ".98 .96", config.Card, 22);

            var visible = kits.Skip(page * perPage).Take(perPage).ToList();

            for (int i = 0; i < visible.Count; i++)
            {
                int row = i / 4;
                int col = i % 4;

                float x = .075f + col * .215f;
                float top = .76f - row * .30f;
                float bottom = top - .265f;

                AddKitCard(c, player, visible[i],
                    $"{x.ToString(CultureInfo.InvariantCulture)} {bottom.ToString(CultureInfo.InvariantCulture)}",
                    $"{(x + .195f).ToString(CultureInfo.InvariantCulture)} {top.ToString(CultureInfo.InvariantCulture)}");
            }

            if (pages > 1)
            {
                if (page > 0)
                    Button(c, PlayerUi, "‹", $"mk.player {page - 1}", ".35 .045", ".41 .095", config.Card, 22);

                Text(c, PlayerUi, $"{page + 1} / {pages}", ".42 .045", ".58 .095", 13, config.Muted);

                if (page < pages - 1)
                    Button(c, PlayerUi, "›", $"mk.player {page + 1}", ".59 .045", ".65 .095", config.Card, 22);
            }

            Button(c, PlayerUi, "HUD", "mk.hud", ".82 .045", ".91 .095", config.SecondaryBlue, 11);

            CuiHelper.AddUi(player, c);
        }

        private void AddKitCard(
            CuiElementContainer c, BasePlayer player, KitData kit,
            string min, string max)
        {
            bool permissionOk = string.IsNullOrEmpty(kit.Permission) ||
                permission.UserHasPermission(player.UserIDString, kit.Permission);

            double cd = GetCooldown(player, kit.Name);
            var pd = GetPlayerData(player.userID);

            bool claimed = pd.Claimed.Contains(kit.Name);
            bool maxed = kit.MaxUses > 0 && GetUses(player, kit.Name) >= kit.MaxUses;
            bool usable = permissionOk && cd <= 0 && !claimed && !maxed;

            string panel = CuiHelper.GetGuid();

            c.Add(new CuiPanel
            {
                Image = new CuiImageComponent { Color = C(config.Card, .98f) },
                RectTransform =
                    {
                    AnchorMin = min, AnchorMax = max
                }
            }, PlayerUi, panel);

            c.Add(new CuiPanel
            {
                Image = new CuiImageComponent { Color = C(usable ? config.PrimaryBlue : "#273746") },
                RectTransform =
                    {
                    AnchorMin = "0 0", AnchorMax = ".018 1"
                }
            }, panel);

            if (!string.IsNullOrEmpty(kit.ImageUrl))
            {
                c.Add(new CuiElement
                {
                    Parent = panel,
                    Components =
                    {
                        new CuiRawImageComponent
                        {
                            Url = kit.ImageUrl,
                            Color = "1 1 1 .96"
                        },
                        new CuiRectTransformComponent
                        {
                            AnchorMin = ".08 .50",
                            AnchorMax = ".92 .91"
                        }
                    }
                });
            }

            Text(c, panel, kit.Name.ToUpperInvariant(), ".07 .38", ".93 .50",
                16, usable ? config.Text : config.Muted, TextAnchor.MiddleCenter, true);

            Text(c, panel,
                string.IsNullOrEmpty(kit.Description) ? $"{kit.Items.Count} item(s)" : kit.Description,
                ".07 .29", ".93 .38", 9, config.Muted);

            string status;
            string color;

            if (!permissionOk)
            {
                status = "LOCKED";
                color = "#273746";
            }
            else if (claimed)
            {
                status = "CLAIMED";
                color = "#273746";
            }
            else if (cd > 0)
            {
                status = FormatTime(cd);
                color = "#273746";
            }
            else if (maxed)
            {
                status = "MAX USES";
                color = "#273746";
            }
            else
            {
                status = "CLAIM KIT";
                color = config.PrimaryBlue;
            }

            Button(c, panel, status,
                usable ? $"mk.claim {kit.Name}" : "",
                ".10 .07", ".90 .23", color, 10);
        }

        #endregion

        #region HUD

        private void ShowHud(BasePlayer player)
        {
            if (player == null || !config.ShowHud) return;

            var pd = GetPlayerData(player.userID);
            if (!pd.HudEnabled) return;

            CuiHelper.DestroyUi(player, HudUi);

            var kits = data.Kits.Values
                .Where(k => k.Enabled)
                .OrderBy(k => k.Order)
                .ThenBy(k => k.Name)
                .Take(4)
                .ToList();

            if (kits.Count == 0) return;

            var c = new CuiElementContainer();

            c.Add(new CuiPanel
            {
                Image = new CuiImageComponent { Color = C(config.Background, .88f) },
                RectTransform =
                    {
                    AnchorMin = ".015 .80",
                    AnchorMax = ".235 .965"
                }
            }, "Overlay", HudUi);

            Text(c, HudUi, "KITS", ".05 .78", ".95 .96", 14, config.PrimaryBlue, TextAnchor.MiddleCenter, true);

            float width = .92f / kits.Count;

            for (int i = 0; i < kits.Count; i++)
            {
                float min = .04f + i * width;
                float max = min + width - .012f;
                double cd = GetCooldown(player, kits[i].Name);

                Text(c, HudUi, kits[i].Name.ToUpperInvariant(),
                    $"{min} .43", $"{max} .68", 8, config.Text, TextAnchor.MiddleCenter, true);

                Button(c, HudUi, cd > 0 ? FormatTime(cd) : "READY",
                    cd <= 0 ? $"mk.claim {kits[i].Name}" : "",
                    $"{min} .10", $"{max} .40",
                    cd <= 0 ? config.PrimaryBlue : "#273746", 8);
            }

            CuiHelper.AddUi(player, c);
        }

        #endregion

        #region Admin List

        private void ShowAdmin(BasePlayer player)
        {
            CloseAdminUi(player);

            var c = new CuiElementContainer();

            c.Add(new CuiPanel
            {
                Image = new CuiImageComponent { Color = C(config.Background, .99f) },
                RectTransform =
                    {
                    AnchorMin = "0 0", AnchorMax = "1 1"
                },
                CursorEnabled = true
            }, "Overlay", AdminUi);

            c.Add(new CuiPanel
            {
                Image = new CuiImageComponent { Color = C(config.PrimaryBlue) },
                RectTransform =
                    {
                    AnchorMin = "0 .965", AnchorMax = "1 1"
                }
            }, AdminUi);

            Text(c, AdminUi, "KIT MANAGER", ".05 .89", ".95 .96", 28, config.Text, TextAnchor.MiddleLeft, true);
            Text(c, AdminUi, "CREATE • EDIT • DELETE • ORGANIZE", ".05 .85", ".95 .89", 10, config.Muted, TextAnchor.MiddleLeft);

            Button(c, AdminUi, "×", "mk.close", ".94 .90", ".98 .96", config.Card, 22);
            Button(c, AdminUi, "+ CREATE KIT", "mk.new NewKit", ".05 .76", ".23 .82", config.PrimaryBlue, 11);

            var kits = data.Kits.Values.OrderBy(k => k.Order).ThenBy(k => k.Name).ToList();

            float y = .71f;

            foreach (var kit in kits)
            {
                if (y < .12f) break;

                string state = kit.Enabled ? "ONLINE" : "OFFLINE";
                string label = $"{kit.Name}   •   {state}   •   {kit.Items.Count} items";

                Button(c, AdminUi, label, $"mk.edit {kit.Name}",
                    ".05 " + (y - .052f).ToString(CultureInfo.InvariantCulture),
                    ".43 " + y.ToString(CultureInfo.InvariantCulture),
                    kit.Enabled ? config.Card : "#202D38", 10);

                y -= .062f;
            }

            Text(c, AdminUi,
                "Select a kit to open the full visual editor.",
                ".48 .64", ".93 .72", 14, config.Muted);

            Text(c, AdminUi,
                "Everything is stored in data/ModernKits.json.",
                ".48 .58", ".93 .64", 10, config.Muted);

            CuiHelper.AddUi(player, c);
        }

        private void CloseAdminUi(BasePlayer player)
        {
            CuiHelper.DestroyUi(player, AdminUi);
            CuiHelper.DestroyUi(player, EditorUi);
            CuiHelper.DestroyUi(player, ItemUi);
        }

        #endregion

        #region Editor

        private void ShowEditor(BasePlayer player, string kitName)
        {
            if (!data.Kits.TryGetValue(kitName, out var kit))
            {
                ShowAdmin(player);
                return;
            }

            CuiHelper.DestroyUi(player, AdminUi);
            CuiHelper.DestroyUi(player, EditorUi);
            CuiHelper.DestroyUi(player, ItemUi);

            var c = new CuiElementContainer();

            c.Add(new CuiPanel
            {
                Image = new CuiImageComponent { Color = C(config.Background, .99f) },
                RectTransform =
                    {
                    AnchorMin = "0 0", AnchorMax = "1 1"
                },
                CursorEnabled = true
            }, "Overlay", EditorUi);

            c.Add(new CuiPanel
            {
                Image = new CuiImageComponent { Color = C(config.PrimaryBlue) },
                RectTransform =
                    {
                    AnchorMin = "0 .965", AnchorMax = "1 1"
                }
            }, EditorUi);

            Text(c, EditorUi, $"EDIT KIT  /  {kit.Name}",
                ".05 .89", ".90 .96", 25, config.Text, TextAnchor.MiddleLeft, true);

            Button(c, EditorUi, "×", "mk.close", ".94 .90", ".98 .96", config.Card, 22);
            Button(c, EditorUi, "‹ BACK", "mk.admin", ".05 .045", ".15 .095", config.Card, 10);

            // Left settings
            Text(c, EditorUi, "KIT SETTINGS", ".05 .81", ".40 .85", 13, config.PrimaryBlue, TextAnchor.MiddleLeft, true);

            Text(c, EditorUi, "NAME", ".05 .76", ".40 .79", 9, config.Muted, TextAnchor.MiddleLeft);
            Input(c, EditorUi, $"mk.save_name {kit.Name}", kit.Name, ".05 .71", ".40 .76");

            Text(c, EditorUi, "DESCRIPTION", ".05 .67", ".40 .70", 9, config.Muted, TextAnchor.MiddleLeft);
            Input(c, EditorUi, $"mk.save_desc {kit.Name}", kit.Description, ".05 .62", ".40 .67");

            Text(c, EditorUi, "PERMISSION (blank = public)", ".05 .58", ".40 .61", 9, config.Muted, TextAnchor.MiddleLeft);
            Input(c, EditorUi, $"mk.save_permission {kit.Name}", kit.Permission, ".05 .53", ".40 .58");

            Text(c, EditorUi, "ICON / IMAGE URL", ".05 .49", ".40 .52", 9, config.Muted, TextAnchor.MiddleLeft);
            Input(c, EditorUi, $"mk.save_image {kit.Name}", kit.ImageUrl, ".05 .44", ".40 .49");

            Text(c, EditorUi, "CATEGORY", ".05 .40", ".40 .43", 9, config.Muted, TextAnchor.MiddleLeft);
            Input(c, EditorUi, $"mk.save_category {kit.Name}", kit.Category, ".05 .35", ".40 .40");

            Text(c, EditorUi, "COOLDOWN (seconds)", ".05 .31", ".40 .34", 9, config.Muted, TextAnchor.MiddleLeft);
            Input(c, EditorUi, $"mk.save_cooldown {kit.Name}", kit.Cooldown.ToString(CultureInfo.InvariantCulture), ".05 .26", ".40 .31");

            Text(c, EditorUi, "MAX USES (0 = unlimited)", ".05 .22", ".40 .25", 9, config.Muted, TextAnchor.MiddleLeft);
            Input(c, EditorUi, $"mk.save_maxuses {kit.Name}", kit.MaxUses.ToString(), ".05 .17", ".40 .22");

            Button(c, EditorUi, kit.Enabled ? "DISABLE KIT" : "ENABLE KIT",
                $"mk.toggle {kit.Name}", ".05 .10", ".19 .15",
                kit.Enabled ? config.SecondaryBlue : config.Success, 10);

            Button(c, EditorUi, kit.OneTime ? "ONE-TIME: ON" : "ONE-TIME: OFF",
                $"mk.onetime {kit.Name}", ".21 .10", ".40 .15", config.Card, 10);

            // Right preview/actions
            Text(c, EditorUi, "KIT PREVIEW", ".45 .81", ".94 .85", 13, config.PrimaryBlue, TextAnchor.MiddleLeft, true);

            string preview = CuiHelper.GetGuid();

            c.Add(new CuiPanel
            {
                Image = new CuiImageComponent { Color = C(config.Card) },
                RectTransform =
                    {
                    AnchorMin = ".45 .51",
                    AnchorMax = ".94 .80"
                }
            }, EditorUi, preview);

            if (!string.IsNullOrEmpty(kit.ImageUrl))
            {
                c.Add(new CuiElement
                {
                    Parent = preview,
                    Components =
                    {
                        new CuiRawImageComponent { Url = kit.ImageUrl },
                        new CuiRectTransformComponent
                        {
                            AnchorMin = ".04 .16",
                            AnchorMax = ".30 .88"
                        }
                    }
                });
            }

            Text(c, preview, kit.Name, ".34 .55", ".95 .82", 19, config.Text, TextAnchor.MiddleLeft, true);
            Text(c, preview, kit.Description, ".34 .36", ".95 .57", 10, config.Muted, TextAnchor.MiddleLeft);
            Text(c, preview, $"{kit.Items.Count} items  •  {kit.Category}",
                ".34 .17", ".95 .35", 9, config.Muted, TextAnchor.MiddleLeft);

            Button(c, EditorUi, "CAPTURE MY INVENTORY",
                $"mk.capture {kit.Name}", ".45 .43", ".66 .49", config.PrimaryBlue, 10);

            Button(c, EditorUi, "RESET ALL PLAYER USES",
                $"mk.reset {kit.Name}", ".68 .43", ".94 .49", config.Danger, 10);

            Text(c, EditorUi, "KIT ITEMS", ".45 .37", ".94 .41", 13, config.PrimaryBlue, TextAnchor.MiddleLeft, true);

            float itemY = .31f;

            for (int i = 0; i < kit.Items.Count && i < 8; i++)
            {
                var item = kit.Items[i];
                float x = .45f + (i % 4) * .125f;
                float top = itemY - (i / 4) * .12f;

                string card = CuiHelper.GetGuid();

                c.Add(new CuiPanel
                {
                    Image = new CuiImageComponent { Color = C(config.Panel) },
                    RectTransform =
                    {
                        AnchorMin = $"{x.ToString(CultureInfo.InvariantCulture)} {(top - .105f).ToString(CultureInfo.InvariantCulture)}",
                        AnchorMax = $"{(x + .115f).ToString(CultureInfo.InvariantCulture)} {top.ToString(CultureInfo.InvariantCulture)}"
                    }
                }, EditorUi, card);

                Text(c, card, item.ShortName, ".03 .52", ".97 .86", 8, config.Text, TextAnchor.MiddleCenter, true);
                Text(c, card, $"x{item.Amount}", ".03 .25", ".97 .53", 10, config.PrimaryBlue, TextAnchor.MiddleCenter);
                Button(c, card, "EDIT", $"mk.item {kit.Name} {i}",
                    ".12 .05", ".88 .23", config.SecondaryBlue, 8);
            }

            if (kit.Items.Count > 8)
            {
                Text(c, EditorUi, $"+ {kit.Items.Count - 8} more items",
                    ".45 .06", ".70 .10", 9, config.Muted, TextAnchor.MiddleLeft);
            }

            Button(c, EditorUi, "DELETE KIT",
                $"mk.delete {kit.Name}", ".75 .045", ".94 .095", config.Danger, 10);

            CuiHelper.AddUi(player, c);
        }

        #endregion

        #region Item Editor

        private void ShowItemEditor(BasePlayer player, string kitName, int index)
        {
            if (!data.Kits.TryGetValue(kitName, out var kit) ||
                index < 0 || index >= kit.Items.Count)
            {
                ShowEditor(player, kitName);
                return;
            }

            CuiHelper.DestroyUi(player, ItemUi);

            var item = kit.Items[index];
            var c = new CuiElementContainer();

            c.Add(new CuiPanel
            {
                Image = new CuiImageComponent { Color = C(config.Background, .995f) },
                RectTransform =
                    {
                    AnchorMin = ".25 .18",
                    AnchorMax = ".75 .82"
                },
                CursorEnabled = true
            }, "Overlay", ItemUi);

            c.Add(new CuiPanel
            {
                Image = new CuiImageComponent { Color = C(config.PrimaryBlue) },
                RectTransform =
                    {
                    AnchorMin = "0 .93",
                    AnchorMax = "1 1"
                }
            }, ItemUi);

            Text(c, ItemUi, "ITEM EDITOR",
                ".06 .85", ".82 .94", 20, config.Text, TextAnchor.MiddleLeft, true);

            Button(c, ItemUi, "×", "mk.close", ".90 .90", ".97 .98", config.Card, 20);

            Text(c, ItemUi, item.ShortName,
                ".06 .76", ".94 .84", 16, config.PrimaryBlue, TextAnchor.MiddleCenter, true);

            Text(c, ItemUi, "AMOUNT", ".07 .68", ".44 .72", 9, config.Muted, TextAnchor.MiddleLeft);
            Input(c, ItemUi, $"mk.item_amount {kitName} {index}",
                item.Amount.ToString(), ".07 .61", ".44 .68");

            Text(c, ItemUi, "SKIN ID", ".56 .68", ".93 .72", 9, config.Muted, TextAnchor.MiddleLeft);
            Input(c, ItemUi, $"mk.item_skin {kitName} {index}",
                item.Skin.ToString(), ".56 .61", ".93 .68");

            Text(c, ItemUi, "CONDITION", ".07 .53", ".44 .57", 9, config.Muted, TextAnchor.MiddleLeft);
            Input(c, ItemUi, $"mk.item_condition {kitName} {index}",
                item.Condition.ToString(CultureInfo.InvariantCulture), ".07 .46", ".44 .53");

            Text(c, ItemUi, "CUSTOM NAME", ".56 .53", ".93 .57", 9, config.Muted, TextAnchor.MiddleLeft);
            Input(c, ItemUi, $"mk.item_name {kitName} {index}",
                item.CustomName, ".56 .46", ".93 .53");

            Text(c, ItemUi, "CONTAINER: main / belt / wear", ".07 .38", ".44 .42", 9, config.Muted, TextAnchor.MiddleLeft);
            Input(c, ItemUi, $"mk.item_container {kitName} {index}",
                item.Container, ".07 .31", ".44 .38");

            Text(c, ItemUi, "AMMO / WEAPON DATA",
                ".56 .38", ".93 .42", 9, config.Muted, TextAnchor.MiddleLeft);

            Text(c, ItemUi,
                item.Ammo > 0 ? $"Ammo: {item.Ammo}  •  {item.AmmoType}" : "No magazine data",
                ".56 .31", ".93 .38", 10, config.Text, TextAnchor.MiddleLeft);

            Button(c, ItemUi, "REMOVE ITEM",
                $"mk.itemremove {kitName} {index}",
                ".07 .20", ".44 .27", config.Danger, 10);

            Button(c, ItemUi, "DONE",
                $"mk.edit {kitName}",
                ".56 .20", ".93 .27", config.PrimaryBlue, 10);

            CuiHelper.AddUi(player, c);
        }

        #endregion

        #region Inventory / Claim

        private List<KitItem> CaptureInventory(BasePlayer player)
        {
            var list = new List<KitItem>();

            Capture(player.inventory.containerMain, "main", list);
            Capture(player.inventory.containerBelt, "belt", list);
            Capture(player.inventory.containerWear, "wear", list);

            return list;
        }

        private void Capture(ItemContainer container, string containerName, List<KitItem> list)
        {
            if (container == null || container.itemList == null) return;

            foreach (var item in container.itemList)
            {
                if (item == null || item.info == null) continue;

                var saved = new KitItem
                {
                    ShortName = item.info.shortname,
                    Amount = item.amount,
                    Skin = item.skin,
                    Condition = item.hasCondition ? item.condition : -1,
                    CustomName = item.name,
                    Container = containerName,
                    Slot = item.position
                };

                var held = item.GetHeldEntity();
                if (held != null)
                {
                    var projectile = held.GetComponent<BaseProjectile>();
                    if (projectile != null)
                    {
                        saved.Ammo = projectile.primaryMagazine.contents;
                        if (projectile.primaryMagazine.ammoType != null)
                            saved.AmmoType = projectile.primaryMagazine.ammoType.shortname;
                    }
                }

                list.Add(saved);
            }
        }

        private void ClaimKit(BasePlayer player, string name)
        {
            if (!data.Kits.TryGetValue(name, out var kit))
            {
                player.ChatMessage("Kit not found.");
                return;
            }

            if (!CanUse(player, kit, out var reason))
            {
                player.ChatMessage($"<color=#1688FF>Modern Kits:</color> {reason}");
                return;
            }

            int given = 0;

            foreach (var saved in kit.Items)
            {
                if (string.IsNullOrEmpty(saved.ShortName)) continue;

                var item = ItemManager.CreateByName(
                    saved.ShortName,
                    Mathf.Max(1, saved.Amount),
                    saved.Skin);

                if (item == null) continue;

                if (!string.IsNullOrEmpty(saved.CustomName))
                    item.name = saved.CustomName;

                if (saved.Condition >= 0 && item.hasCondition)
                    item.condition = Mathf.Clamp(saved.Condition, 0, item.maxCondition);

                if (saved.Container == "belt")
                    player.inventory.containerBelt.GiveItem(item);
                else if (saved.Container == "wear")
                    player.inventory.containerWear.GiveItem(item);
                else
                    player.inventory.containerMain.GiveItem(item);

                var held = item.GetHeldEntity();
                if (held != null && saved.Ammo > 0)
                {
                    var projectile = held.GetComponent<BaseProjectile>();
                    if (projectile != null)
                    {
                        projectile.primaryMagazine.contents = saved.Ammo;

                        if (!string.IsNullOrEmpty(saved.AmmoType))
                        {
                            var ammo = ItemManager.FindItemDefinition(saved.AmmoType);
                            if (ammo != null)
                                projectile.primaryMagazine.ammoType = ammo;
                        }
                    }
                }

                given++;
            }

            if (given == 0)
            {
                player.ChatMessage("This kit has no valid items.");
                return;
            }

            var pd = GetPlayerData(player.userID);
            pd.Uses[kit.Name] = GetUses(player, kit.Name) + 1;

            if (kit.OneTime)
                pd.Claimed.Add(kit.Name);

            if (kit.Cooldown > 0)
                pd.Cooldowns[kit.Name] =
                    DateTimeOffset.UtcNow.ToUnixTimeSeconds() + kit.Cooldown;

            SaveData();

            player.ChatMessage(
                $"<color=#1688FF>Modern Kits:</color> You received <color=#4AA3FF>{kit.Name}</color>."
            );
        }

        private bool CanUse(BasePlayer player, KitData kit, out string reason)
        {
            reason = "";

            if (!kit.Enabled)
            {
                reason = "This kit is disabled.";
                return false;
            }

            if (!string.IsNullOrEmpty(kit.Permission) &&
                !permission.UserHasPermission(player.UserIDString, kit.Permission))
            {
                reason = "You do not have permission for this kit.";
                return false;
            }

            var pd = GetPlayerData(player.userID);

            if (kit.OneTime && pd.Claimed.Contains(kit.Name))
            {
                reason = "You have already claimed this kit.";
                return false;
            }

            if (kit.MaxUses > 0 && GetUses(player, kit.Name) >= kit.MaxUses)
            {
                reason = "You reached the maximum uses.";
                return false;
            }

            double cd = GetCooldown(player, kit.Name);
            if (cd > 0)
            {
                reason = $"Available in {FormatTime(cd)}.";
                return false;
            }

            if (kit.Items == null || kit.Items.Count == 0)
            {
                reason = "This kit has no items.";
                return false;
            }

            return true;
        }

        private double GetCooldown(BasePlayer player, string name)
        {
            var pd = GetPlayerData(player.userID);

            if (!pd.Cooldowns.TryGetValue(name, out var expires))
                return 0;

            double remaining =
                expires - DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            if (remaining <= 0)
            {
                pd.Cooldowns.Remove(name);
                return 0;
            }

            return remaining;
        }

        private int GetUses(BasePlayer player, string name)
        {
            var pd = GetPlayerData(player.userID);
            return pd.Uses.TryGetValue(name, out var uses) ? uses : 0;
        }

        private string FormatTime(double seconds)
        {
            var t = TimeSpan.FromSeconds(Math.Max(0, seconds));

            if (t.TotalDays >= 1) return $"{(int)t.TotalDays}d {t.Hours:00}h";
            if (t.TotalHours >= 1) return $"{(int)t.TotalHours}h {t.Minutes:00}m";
            if (t.TotalMinutes >= 1) return $"{t.Minutes}m {t.Seconds:00}s";
            return $"{t.Seconds}s";
        }

        #endregion

        private string ArgString(ConsoleSystem.Arg arg, int index)
        {
            if (arg == null || arg.Args == null || index < 0 || index >= arg.Args.Length)
                return string.Empty;

            return arg.Args[index].ToString();
        }

        private string ArgJoined(ConsoleSystem.Arg arg, int startIndex)
        {
            if (arg == null || arg.Args == null || startIndex >= arg.Args.Length)
                return string.Empty;

            var values = new List<string>();
            for (int i = startIndex; i < arg.Args.Length; i++)
                values.Add(arg.Args[i].ToString());

            return string.Join(" ", values);
        }

        #region Helpers

        private bool IsAdmin(BasePlayer player)
        {
            return player != null &&
                (player.IsAdmin ||
                 permission.UserHasPermission(player.UserIDString, config.AdminPermission));
        }

        private string CleanName(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "NewKit";

            value = value.Trim()
                .Replace("/", "")
                .Replace("\\", "")
                .Replace("\"", "")
                .Replace("'", "")
                .Replace(" ", "_");

            return value.Length > 32 ? value.Substring(0, 32) : value;
        }

        #endregion
    }
}
