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
    [Info("ModernKits", "OpenAI", "1.0.0")]
    [Description("Modern blue Carbon kit system with player UI, admin editor, cooldowns and URL images.")]
    public class ModernKits : CarbonPlugin
    {
        #region Configuration

        private PluginConfig config;

        private class PluginConfig
        {
            [JsonProperty("Admin permission")]
            public string AdminPermission = "modernkits.admin";

            [JsonProperty("Default kit permission")]
            public string DefaultPermission = "modernkits.use";

            [JsonProperty("Open player UI command")]
            public string PlayerCommand = "kit";

            [JsonProperty("Open admin UI command")]
            public string AdminCommand = "kitadmin";

            [JsonProperty("Show player HUD")]
            public bool ShowHud = true;

            [JsonProperty("HUD update interval seconds")]
            public float HudInterval = 1f;

            [JsonProperty("Maximum kits displayed per page")]
            public int KitsPerPage = 8;

            [JsonProperty("Blue primary color")]
            public string PrimaryColor = "#1688FF";

            [JsonProperty("Blue secondary color")]
            public string SecondaryColor = "#0757B8";

            [JsonProperty("Dark background")]
            public string BackgroundColor = "#08111D";

            [JsonProperty("Panel background")]
            public string PanelColor = "#0D1B2A";

            [JsonProperty("Card background")]
            public string CardColor = "#102438";

            [JsonProperty("Text color")]
            public string TextColor = "#FFFFFF";

            [JsonProperty("Muted text color")]
            public string MutedTextColor = "#8295AA";

            [JsonProperty("Locked color")]
            public string LockedColor = "#263442";
        }

        protected override void LoadDefaultConfig()
        {
            config = new PluginConfig();
        }

        protected override void LoadConfig()
        {
            base.LoadConfig();

            try
            {
                config = Config.ReadObject<PluginConfig>();
            }
            catch
            {
                PrintWarning("Configuration file was invalid. Creating a new one.");
                LoadDefaultConfig();
            }

            SaveConfig();
        }

        protected override void SaveConfig()
        {
            Config.WriteObject(config, true);
        }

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
            public string Name;
            public string Description = "";
            public string Permission = "";
            public string ImageUrl = "";
            public string Category = "General";

            public float Cooldown = 0f;

            public bool Enabled = true;
            public bool OneTime = false;

            public int MaxUses = 0;
            public int Order = 0;

            public List<KitItem> Items = new List<KitItem>();
        }

        private class KitItem
        {
            public string ShortName;
            public int Amount;
            public ulong Skin;
            public float Condition = -1f;
            public int Ammo;
            public string AmmoType;
            public string CustomName;

            public string Container;
            public int Slot;
        }

        private class PlayerData
        {
            public Dictionary<string, double> Cooldowns =
                new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

            public Dictionary<string, int> Uses =
                new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            public HashSet<string> ClaimedOneTime =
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

            if (data == null)
                data = new StoredData();

            if (data.Kits == null)
                data.Kits = new Dictionary<string, KitData>(StringComparer.OrdinalIgnoreCase);

            if (data.Players == null)
                data.Players = new Dictionary<ulong, PlayerData>();
        }

        private void SaveData()
        {
            Interface.Oxide.DataFileSystem.WriteObject(Name, data);
        }

        private PlayerData GetPlayerData(ulong userId)
        {
            if (!data.Players.TryGetValue(userId, out var player))
            {
                player = new PlayerData();
                data.Players[userId] = player;
            }

            return player;
        }

        #endregion

        #region UI Constants

        private const string UI_MAIN = "ModernKits.Main";
        private const string UI_ADMIN = "ModernKits.Admin";
        private const string UI_HUD = "ModernKits.Hud";

        private string Color(string hex, float alpha = 1f)
        {
            UnityEngine.Color color;

            if (!UnityEngine.ColorUtility.TryParseHtmlString(hex, out color))
                color = UnityEngine.Color.white;

            color.a = alpha;

            return $"{color.r:0.###} {color.g:0.###} {color.b:0.###} {color.a:0.###}";
        }

        #endregion

        #region Lifecycle

        private void Init()
        {
            permission.RegisterPermission(config.AdminPermission, this);

            if (!string.IsNullOrEmpty(config.DefaultPermission))
                permission.RegisterPermission(config.DefaultPermission, this);

            LoadData();

            foreach (var kit in data.Kits.Values)
            {
                if (!string.IsNullOrEmpty(kit.Permission))
                    permission.RegisterPermission(kit.Permission, this);
            }
        }

        private void OnServerInitialized()
        {
            foreach (var player in BasePlayer.activePlayerList)
            {
                if (config.ShowHud)
                    timer.Once(2f, () => ShowHud(player));
            }
        }

        private void Unload()
        {
            foreach (var player in BasePlayer.activePlayerList)
                DestroyUI(player);

            SaveData();
        }

        private void OnPlayerConnected(BasePlayer player)
        {
            if (!config.ShowHud)
                return;

            timer.Once(4f, () =>
            {
                if (player != null && player.IsConnected)
                    ShowHud(player);
            });
        }

        #endregion

        #region Commands

        [ChatCommand("kit")]
        private void ChatKit(BasePlayer player, string command, string[] args)
        {
            if (player == null)
                return;

            ShowKitMenu(player, 0);
        }

        [ConsoleCommand("modernkits.open")]
        private void ConsoleOpen(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();

            if (player == null)
                return;

            int page = 0;

            if (arg.Args != null && arg.Args.Length > 0)
                int.TryParse(arg.Args[0], out page);

            ShowKitMenu(player, page);
        }

        [ConsoleCommand("modernkits.close")]
        private void ConsoleClose(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();

            if (player == null)
                return;

            DestroyUI(player);
        }

        [ConsoleCommand("modernkits.claim")]
        private void ConsoleClaim(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();

            if (player == null || arg.Args == null || arg.Args.Length == 0)
                return;

            string kitName = arg.Args[0];

            ClaimKit(player, kitName);

            timer.Once(0.15f, () =>
            {
                if (player != null && player.IsConnected)
                    ShowKitMenu(player, 0);
            });
        }

        [ConsoleCommand("modernkits.hud")]
        private void ConsoleHud(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();

            if (player == null)
                return;

            var pd = GetPlayerData(player.userID);

            pd.HudEnabled = !pd.HudEnabled;

            if (pd.HudEnabled)
                ShowHud(player);
            else
                DestroyHud(player);

            SaveData();
        }

        #endregion

        #region Claiming

        private bool CanUseKit(BasePlayer player, KitData kit, out string reason)
        {
            reason = "";

            if (!kit.Enabled)
            {
                reason = "This kit is currently disabled.";
                return false;
            }

            if (!string.IsNullOrEmpty(kit.Permission) &&
                !permission.UserHasPermission(player.UserIDString, kit.Permission))
            {
                reason = "You don't have permission to use this kit.";
                return false;
            }

            var pd = GetPlayerData(player.userID);

            if (kit.OneTime && pd.ClaimedOneTime.Contains(kit.Name))
            {
                reason = "You have already claimed this kit.";
                return false;
            }

            if (kit.MaxUses > 0)
            {
                int uses = GetUses(player, kit.Name);

                if (uses >= kit.MaxUses)
                {
                    reason = "You have reached the maximum uses for this kit.";
                    return false;
                }
            }

            double remaining = GetCooldown(player, kit.Name);

            if (remaining > 0)
            {
                reason = $"Kit available in {FormatTime(remaining)}.";
                return false;
            }

            if (kit.Items == null || kit.Items.Count == 0)
            {
                reason = "This kit has no items.";
                return false;
            }

            return true;
        }

        private void ClaimKit(BasePlayer player, string kitName)
        {
            if (!data.Kits.TryGetValue(kitName, out var kit))
            {
                player.ChatMessage("<color=#1688FF>Modern Kits:</color> Kit not found.");
                return;
            }

            if (!CanUseKit(player, kit, out var reason))
            {
                player.ChatMessage($"<color=#1688FF>Modern Kits:</color> {reason}");
                return;
            }

            int given = 0;

            foreach (var saved in kit.Items)
            {
                if (string.IsNullOrEmpty(saved.ShortName))
                    continue;

                Item item = ItemManager.CreateByName(
                    saved.ShortName,
                    Math.Max(1, saved.Amount),
                    saved.Skin
                );

                if (item == null)
                    continue;

                if (!string.IsNullOrEmpty(saved.CustomName))
                    item.name = saved.CustomName;

                if (saved.Condition >= 0f)
                    item.condition = Mathf.Clamp(saved.Condition, 0f, item.maxCondition);

                if (item.info != null && item.GetHeldEntity() != null)
                {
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
                }

                if (saved.Container == "belt")
                    player.inventory.containerBelt.GiveItem(item);
                else if (saved.Container == "wear")
                    player.inventory.containerWear.GiveItem(item);
                else
                    player.inventory.containerMain.GiveItem(item);

                given++;
            }

            if (given == 0)
            {
                player.ChatMessage(
                    "<color=#1688FF>Modern Kits:</color> Nothing could be given from this kit."
                );

                return;
            }

            var pd = GetPlayerData(player.userID);

            pd.Uses[kit.Name] = GetUses(player, kit.Name) + 1;

            if (kit.OneTime)
                pd.ClaimedOneTime.Add(kit.Name);

            if (kit.Cooldown > 0)
                pd.Cooldowns[kit.Name] =
                    DateTimeOffset.UtcNow.ToUnixTimeSeconds() + kit.Cooldown;

            SaveData();

            player.ChatMessage(
                $"<color=#1688FF>Modern Kits:</color> You received <color=#4AA3FF>{kit.Name}</color>."
            );
        }

        private double GetCooldown(BasePlayer player, string kitName)
        {
            var pd = GetPlayerData(player.userID);

            if (!pd.Cooldowns.TryGetValue(kitName, out var expires))
                return 0;

            double remaining =
                expires - DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            if (remaining <= 0)
            {
                pd.Cooldowns.Remove(kitName);
                return 0;
            }

            return remaining;
        }

        private int GetUses(BasePlayer player, string kitName)
        {
            var pd = GetPlayerData(player.userID);

            return pd.Uses.TryGetValue(kitName, out var uses)
                ? uses
                : 0;
        }

        private string FormatTime(double seconds)
        {
            TimeSpan time = TimeSpan.FromSeconds(Math.Max(0, seconds));

            if (time.TotalDays >= 1)
                return $"{(int)time.TotalDays}d {time.Hours:00}h";

            if (time.TotalHours >= 1)
                return $"{(int)time.TotalHours}h {time.Minutes:00}m";

            if (time.TotalMinutes >= 1)
                return $"{time.Minutes}m {time.Seconds:00}s";

            return $"{time.Seconds}s";
        }

        #endregion

        #region Player UI

        private void ShowKitMenu(BasePlayer player, int page)
        {
            DestroyUI(player);

            var kits = data.Kits.Values
                .Where(x => x.Enabled)
                .OrderBy(x => x.Order)
                .ThenBy(x => x.Name)
                .ToList();

            int maxPages = Math.Max(
                1,
                (int)Math.Ceiling(kits.Count / (double)Math.Max(1, config.KitsPerPage))
            );

            page = Mathf.Clamp(page, 0, maxPages - 1);

            var container = new CuiElementContainer();

            container.Add(new CuiPanel
            {
                Image = new CuiImageComponent
                {
                    Color = Color(config.BackgroundColor, 0.98f)
                },
                RectTransform = new CuiRectTransformComponent
                {
                    AnchorMin = "0 0",
                    AnchorMax = "1 1"
                },
                CursorEnabled = true
            }, "Overlay", UI_MAIN);

            container.Add(new CuiPanel
            {
                Image = new CuiImageComponent
                {
                    Color = Color(config.PrimaryColor, 0.9f)
                },
                RectTransform = new CuiRectTransformComponent
                {
                    AnchorMin = "0 0.96",
                    AnchorMax = "1 1"
                }
            }, UI_MAIN);

            AddText(
                container,
                UI_MAIN,
                "KIT CENTER",
                "0.08 0.87",
                "0.92 0.94",
                30,
                config.TextColor,
                TextAnchor.MiddleCenter,
                true
            );

            AddText(
                container,
                UI_MAIN,
                "CLAIM YOUR REWARDS",
                "0.08 0.83",
                "0.92 0.87",
                12,
                config.MutedTextColor,
                TextAnchor.MiddleCenter
            );

            AddButton(
                container,
                UI_MAIN,
                "×",
                "modernkits.close",
                "0.93 0.91",
                "0.97 0.96",
                config.CardColor,
                22
            );

            var visible =
                kits.Skip(page * config.KitsPerPage)
                    .Take(config.KitsPerPage)
                    .ToList();

            for (int i = 0; i < visible.Count; i++)
            {
                int row = i / 4;
                int column = i % 4;

                float left = 0.075f + column * 0.215f;
                float right = left + 0.195f;

                float top = 0.75f - row * 0.30f;
                float bottom = top - 0.265f;

                AddKitCard(
                    container,
                    player,
                    UI_MAIN,
                    visible[i],
                    $"{left.ToString(CultureInfo.InvariantCulture)} {bottom.ToString(CultureInfo.InvariantCulture)}",
                    $"{right.ToString(CultureInfo.InvariantCulture)} {top.ToString(CultureInfo.InvariantCulture)}"
                );
            }

            if (maxPages > 1)
            {
                if (page > 0)
                {
                    AddButton(
                        container,
                        UI_MAIN,
                        "‹",
                        $"modernkits.open {page - 1}",
                        "0.34 0.045",
                        "0.40 0.095",
                        config.CardColor,
                        22
                    );
                }

                AddText(
                    container,
                    UI_MAIN,
                    $"{page + 1} / {maxPages}",
                    "0.42 0.045",
                    "0.58 0.095",
                    14,
                    config.MutedTextColor,
                    TextAnchor.MiddleCenter
                );

                if (page < maxPages - 1)
                {
                    AddButton(
                        container,
                        UI_MAIN,
                        "›",
                        $"modernkits.open {page + 1}",
                        "0.60 0.045",
                        "0.66 0.095",
                        config.CardColor,
                        22
                    );
                }
            }

            AddButton(
                container,
                UI_MAIN,
                "HUD",
                "modernkits.hud",
                "0.82 0.045",
                "0.91 0.095",
                config.SecondaryColor,
                12
            );

            CuiHelper.AddUi(player, container);
        }

        private void AddKitCard(
            CuiElementContainer container,
            BasePlayer player,
            string parent,
            KitData kit,
            string min,
            string max)
        {
            bool permissionAllowed =
                string.IsNullOrEmpty(kit.Permission) ||
                permission.UserHasPermission(player.UserIDString, kit.Permission);

            double cooldown = GetCooldown(player, kit.Name);
            bool oneTimeClaimed =
                GetPlayerData(player.userID).ClaimedOneTime.Contains(kit.Name);

            bool usable =
                permissionAllowed &&
                cooldown <= 0 &&
                !oneTimeClaimed &&
                (kit.MaxUses <= 0 || GetUses(player, kit.Name) < kit.MaxUses);

            string cardColor = usable
                ? Color(config.CardColor, 0.98f)
                : Color(config.CardColor, 0.65f);

            string panelName = CuiHelper.GetGuid();

            container.Add(new CuiPanel
            {
                Image = new CuiImageComponent
                {
                    Color = cardColor
                },
                RectTransform = new CuiRectTransformComponent
                {
                    AnchorMin = min,
                    AnchorMax = max
                }
            }, parent, panelName);

            container.Add(new CuiPanel
            {
                Image = new CuiImageComponent
                {
                    Color = Color(
                        usable ? config.PrimaryColor : config.LockedColor,
                        1f
                    )
                },
                RectTransform = new CuiRectTransformComponent
                {
                    AnchorMin = "0 0",
                    AnchorMax = "0.018 1"
                }
            }, panelName);

            if (!string.IsNullOrEmpty(kit.ImageUrl))
            {
                container.Add(new CuiElement
                {
                    Parent = panelName,
                    Components =
                    {
                        new CuiRawImageComponent
                        {
                            Url = kit.ImageUrl,
                            Color = "1 1 1 0.95"
                        },
                        new CuiRectTransformComponent
                        {
                            AnchorMin = "0.08 0.50",
                            AnchorMax = "0.92 0.91"
                        }
                    }
                });
            }

            AddText(
                container,
                panelName,
                kit.Name.ToUpperInvariant(),
                "0.08 0.38",
                "0.92 0.50",
                17,
                usable ? config.TextColor : config.MutedTextColor,
                TextAnchor.MiddleCenter,
                true
            );

            string description = string.IsNullOrEmpty(kit.Description)
                ? $"{kit.Items.Count} item(s)"
                : kit.Description;

            AddText(
                container,
                panelName,
                description,
                "0.08 0.28",
                "0.92 0.38",
                10,
                config.MutedTextColor,
                TextAnchor.MiddleCenter
            );

            string status;
            string buttonColor;

            if (!permissionAllowed)
            {
                status = "LOCKED";
                buttonColor = config.LockedColor;
            }
            else if (oneTimeClaimed)
            {
                status = "CLAIMED";
                buttonColor = config.LockedColor;
            }
            else if (cooldown > 0)
            {
                status = FormatTime(cooldown);
                buttonColor = config.LockedColor;
            }
            else if (kit.MaxUses > 0 &&
                     GetUses(player, kit.Name) >= kit.MaxUses)
            {
                status = "LIMIT REACHED";
                buttonColor = config.LockedColor;
            }
            else
            {
                status = "CLAIM KIT";
                buttonColor = config.PrimaryColor;
            }

            AddButton(
                container,
                panelName,
                status,
                usable ? $"modernkits.claim {kit.Name}" : "",
                "0.10 0.07",
                "0.90 0.23",
                buttonColor,
                11
            );
        }

        #endregion

        #region HUD

        private void ShowHud(BasePlayer player)
        {
            if (player == null)
                return;

            var pd = GetPlayerData(player.userID);

            if (!config.ShowHud || !pd.HudEnabled)
                return;

            DestroyHud(player);

            var kits = data.Kits.Values
                .Where(x => x.Enabled)
                .OrderBy(x => x.Order)
                .ThenBy(x => x.Name)
                .Take(4)
                .ToList();

            if (kits.Count == 0)
                return;

            var container = new CuiElementContainer();

            container.Add(new CuiPanel
            {
                Image = new CuiImageComponent
                {
                    Color = Color(config.BackgroundColor, 0.88f)
                },
                RectTransform = new CuiRectTransformComponent
                {
                    AnchorMin = "0.015 0.80",
                    AnchorMax = "0.235 0.965"
                }
            }, "Overlay", UI_HUD);

            AddText(
                container,
                UI_HUD,
                "KITS",
                "0.06 0.78",
                "0.94 0.96",
                15,
                config.PrimaryColor,
                TextAnchor.MiddleCenter,
                true
            );

            float width = 0.92f / Math.Max(1, kits.Count);

            for (int i = 0; i < kits.Count; i++)
            {
                float minX = 0.04f + i * width;
                float maxX = minX + width - 0.015f;

                double cooldown = GetCooldown(player, kits[i].Name);

                string text = cooldown > 0
                    ? FormatTime(cooldown)
                    : "READY";

                AddText(
                    container,
                    UI_HUD,
                    kits[i].Name.ToUpperInvariant(),
                    $"{minX.ToString(CultureInfo.InvariantCulture)} 0.43",
                    $"{maxX.ToString(CultureInfo.InvariantCulture)} 0.68",
                    9,
                    config.TextColor,
                    TextAnchor.MiddleCenter,
                    true
                );

                AddButton(
                    container,
                    UI_HUD,
                    text,
                    cooldown <= 0
                        ? $"modernkits.claim {kits[i].Name}"
                        : "",
                    $"{minX.ToString(CultureInfo.InvariantCulture)} 0.10",
                    $"{maxX.ToString(CultureInfo.InvariantCulture)} 0.40",
                    cooldown <= 0
                        ? config.PrimaryColor
                        : config.LockedColor,
                    8
                );
            }

            CuiHelper.AddUi(player, container);
        }

        private void DestroyHud(BasePlayer player)
        {
            CuiHelper.DestroyUi(player, UI_HUD);
        }

        private void DestroyUI(BasePlayer player)
        {
            CuiHelper.DestroyUi(player, UI_MAIN);
            CuiHelper.DestroyUi(player, UI_ADMIN);
            CuiHelper.DestroyUi(player, UI_HUD);
        }

        #endregion

        #region Admin Commands

        [ChatCommand("kitadmin")]
        private void ChatKitAdmin(
            BasePlayer player,
            string command,
            string[] args)
        {
            if (!IsAdmin(player))
            {
                player.ChatMessage(
                    "<color=#1688FF>Modern Kits:</color> No permission."
                );

                return;
            }

            ShowAdminMenu(player);
        }

        private bool IsAdmin(BasePlayer player)
        {
            return player != null &&
                   (player.IsAdmin ||
                    permission.UserHasPermission(
                        player.UserIDString,
                        config.AdminPermission
                    ));
        }

        [ConsoleCommand("modernkits.admin")]
        private void ConsoleAdmin(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();

            if (player == null || !IsAdmin(player))
                return;

            ShowAdminMenu(player);
        }

        [ConsoleCommand("modernkits.admin.new")]
        private void ConsoleAdminNew(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();

            if (player == null || !IsAdmin(player))
                return;

            string name = arg.Args != null && arg.Args.Length > 0
                ? string.Join(" ", arg.Args)
                : $"Kit {data.Kits.Count + 1}";

            name = CleanName(name);

            if (data.Kits.ContainsKey(name))
            {
                player.ChatMessage("A kit with that name already exists.");
                return;
            }

            var kit = new KitData
            {
                Name = name,
                Description = "New kit",
                Permission = "",
                ImageUrl = "",
                Cooldown = 3600,
                Order = data.Kits.Count
            };

            data.Kits[name] = kit;

            SaveData();

            ShowAdminEditor(player, kit);
        }

        [ConsoleCommand("modernkits.admin.select")]
        private void ConsoleAdminSelect(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();

            if (player == null || !IsAdmin(player))
                return;

            if (arg.Args == null || arg.Args.Length == 0)
                return;

            if (!data.Kits.TryGetValue(arg.Args[0], out var kit))
                return;

            ShowAdminEditor(player, kit);
        }

        [ConsoleCommand("modernkits.admin.delete")]
        private void ConsoleAdminDelete(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();

            if (player == null || !IsAdmin(player))
                return;

            if (arg.Args == null || arg.Args.Length == 0)
                return;

            string name = arg.Args[0];

            if (!data.Kits.Remove(name))
                return;

            SaveData();

            ShowAdminMenu(player);
        }

        [ConsoleCommand("modernkits.admin.capture")]
        private void ConsoleAdminCapture(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();

            if (player == null || !IsAdmin(player))
                return;

            if (arg.Args == null || arg.Args.Length == 0)
                return;

            if (!data.Kits.TryGetValue(arg.Args[0], out var kit))
                return;

            kit.Items = CaptureInventory(player);

            SaveData();

            player.ChatMessage(
                $"<color=#1688FF>Modern Kits:</color> Captured {kit.Items.Count} item(s) into <color=#4AA3FF>{kit.Name}</color>."
            );

            ShowAdminEditor(player, kit);
        }

        [ConsoleCommand("modernkits.admin.toggle")]
        private void ConsoleAdminToggle(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();

            if (player == null || !IsAdmin(player))
                return;

            if (arg.Args == null || arg.Args.Length == 0)
                return;

            if (!data.Kits.TryGetValue(arg.Args[0], out var kit))
                return;

            kit.Enabled = !kit.Enabled;

            SaveData();

            ShowAdminEditor(player, kit);
        }

        [ConsoleCommand("modernkits.admin.onetime")]
        private void ConsoleAdminOneTime(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();

            if (player == null || !IsAdmin(player))
                return;

            if (arg.Args == null || arg.Args.Length == 0)
                return;

            if (!data.Kits.TryGetValue(arg.Args[0], out var kit))
                return;

            kit.OneTime = !kit.OneTime;

            SaveData();

            ShowAdminEditor(player, kit);
        }

        [ConsoleCommand("modernkits.admin.cooldown")]
        private void ConsoleAdminCooldown(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();

            if (player == null || !IsAdmin(player))
                return;

            if (arg.Args == null || arg.Args.Length < 2)
                return;

            if (!data.Kits.TryGetValue(arg.Args[0], out var kit))
                return;

            if (!float.TryParse(
                    arg.Args[1],
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out var cooldown))
                return;

            kit.Cooldown = Math.Max(0, cooldown);

            SaveData();

            ShowAdminEditor(player, kit);
        }

        [ConsoleCommand("modernkits.admin.maxuses")]
        private void ConsoleAdminMaxUses(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();

            if (player == null || !IsAdmin(player))
                return;

            if (arg.Args == null || arg.Args.Length < 2)
                return;

            if (!data.Kits.TryGetValue(arg.Args[0], out var kit))
                return;

            if (!int.TryParse(arg.Args[1], out var max))
                return;

            kit.MaxUses = Math.Max(0, max);

            SaveData();

            ShowAdminEditor(player, kit);
        }

        [ConsoleCommand("modernkits.admin.image")]
        private void ConsoleAdminImage(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();

            if (player == null || !IsAdmin(player))
                return;

            if (arg.Args == null || arg.Args.Length < 2)
                return;

            if (!data.Kits.TryGetValue(arg.Args[0], out var kit))
                return;

            kit.ImageUrl = string.Join(" ", arg.Args.Skip(1));

            SaveData();

            ShowAdminEditor(player, kit);
        }

        [ConsoleCommand("modernkits.admin.description")]
        private void ConsoleAdminDescription(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();

            if (player == null || !IsAdmin(player))
                return;

            if (arg.Args == null || arg.Args.Length < 2)
                return;

            if (!data.Kits.TryGetValue(arg.Args[0], out var kit))
                return;

            kit.Description = string.Join(" ", arg.Args.Skip(1));

            SaveData();

            ShowAdminEditor(player, kit);
        }

        [ConsoleCommand("modernkits.admin.permission")]
        private void ConsoleAdminPermission(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();

            if (player == null || !IsAdmin(player))
                return;

            if (arg.Args == null || arg.Args.Length < 2)
                return;

            if (!data.Kits.TryGetValue(arg.Args[0], out var kit))
                return;

            kit.Permission = arg.Args[1].ToLowerInvariant();

            if (!string.IsNullOrEmpty(kit.Permission))
                permission.RegisterPermission(kit.Permission, this);

            SaveData();

            ShowAdminEditor(player, kit);
        }

        [ConsoleCommand("modernkits.admin.resetuses")]
        private void ConsoleAdminResetUses(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();

            if (player == null || !IsAdmin(player))
                return;

            if (arg.Args == null || arg.Args.Length == 0)
                return;

            string kitName = arg.Args[0];

            foreach (var pd in data.Players.Values)
            {
                pd.Cooldowns.Remove(kitName);
                pd.Uses.Remove(kitName);
                pd.ClaimedOneTime.Remove(kitName);
            }

            SaveData();

            if (data.Kits.TryGetValue(kitName, out var kit))
                ShowAdminEditor(player, kit);
        }

        #endregion

        #region Admin UI

        private void ShowAdminMenu(BasePlayer player)
        {
            DestroyUI(player);

            var container = new CuiElementContainer();

            container.Add(new CuiPanel
            {
                Image = new CuiImageComponent
                {
                    Color = Color(config.BackgroundColor, 0.99f)
                },
                RectTransform = new CuiRectTransformComponent
                {
                    AnchorMin = "0 0",
                    AnchorMax = "1 1"
                },
                CursorEnabled = true
            }, "Overlay", UI_ADMIN);

            container.Add(new CuiPanel
            {
                Image = new CuiImageComponent
                {
                    Color = Color(config.PrimaryColor)
                },
                RectTransform = new CuiRectTransformComponent
                {
                    AnchorMin = "0 0.96",
                    AnchorMax = "1 1"
                }
            }, UI_ADMIN);

            AddText(
                container,
                UI_ADMIN,
                "KIT MANAGER",
                "0.05 0.89",
                "0.95 0.96",
                28,
                config.TextColor,
                TextAnchor.MiddleLeft,
                true
            );

            AddText(
                container,
                UI_ADMIN,
                "ADMINISTRATION",
                "0.05 0.85",
                "0.95 0.89",
                11,
                config.MutedTextColor,
                TextAnchor.MiddleLeft
            );

            AddButton(
                container,
                UI_ADMIN,
                "×",
                "modernkits.close",
                "0.94 0.91",
                "0.98 0.96",
                config.CardColor,
                20
            );

            AddButton(
                container,
                UI_ADMIN,
                "+ CREATE KIT",
                "modernkits.admin.new NewKit",
                "0.05 0.76",
                "0.22 0.82",
                config.PrimaryColor,
                12
            );

            var kits = data.Kits.Values
                .OrderBy(x => x.Order)
                .ThenBy(x => x.Name)
                .ToList();

            float y = 0.72f;

            foreach (var kit in kits)
            {
                AddButton(
                    container,
                    UI_ADMIN,
                    $"{kit.Name}  •  {(kit.Enabled ? "ENABLED" : "DISABLED")}",
                    $"modernkits.admin.select {kit.Name}",
                    "0.05 " + (y - 0.055f).ToString(CultureInfo.InvariantCulture),
                    "0.30 " + y.ToString(CultureInfo.InvariantCulture),
                    kit.Enabled
                        ? config.CardColor
                        : config.LockedColor,
                    11
                );

                y -= 0.065f;

                if (y < 0.12f)
                    break;
            }

            AddText(
                container,
                UI_ADMIN,
                "Select a kit to edit its settings.",
                "0.36 0.70",
                "0.92 0.76",
                13,
                config.MutedTextColor,
                TextAnchor.MiddleCenter
            );

            CuiHelper.AddUi(player, container);
        }

        private void ShowAdminEditor(BasePlayer player, KitData kit)
        {
            DestroyUI(player);

            var container = new CuiElementContainer();

            container.Add(new CuiPanel
            {
                Image = new CuiImageComponent
                {
                    Color = Color(config.BackgroundColor, 0.99f)
                },
                RectTransform = new CuiRectTransformComponent
                {
                    AnchorMin = "0 0",
                    AnchorMax = "1 1"
                },
                CursorEnabled = true
            }, "Overlay", UI_ADMIN);

            container.Add(new CuiPanel
            {
                Image = new CuiImageComponent
                {
                    Color = Color(config.PrimaryColor)
                },
                RectTransform = new CuiRectTransformComponent
                {
                    AnchorMin = "0 0.96",
                    AnchorMax = "1 1"
                }
            }, UI_ADMIN);

            AddText(
                container,
                UI_ADMIN,
                $"EDIT KIT  /  {kit.Name}",
                "0.05 0.89",
                "0.95 0.96",
                25,
                config.TextColor,
                TextAnchor.MiddleLeft,
                true
            );

            AddButton(
                container,
                UI_ADMIN,
                "‹ BACK",
                "modernkits.admin",
                "0.05 0.045",
                "0.16 0.095",
                config.CardColor,
                11
            );

            AddButton(
                container,
                UI_ADMIN,
                "DELETE",
                $"modernkits.admin.delete {kit.Name}",
                "0.84 0.045",
                "0.95 0.095",
                "#7A202B",
                11
            );

            AddFieldLabel(container, "KIT NAME", "0.06", "0.80");
            AddFieldValue(container, kit.Name, "0.06", "0.75");

            AddFieldLabel(container, "DESCRIPTION", "0.06", "0.68");
            AddFieldValue(container, kit.Description, "0.06", "0.63");

            AddFieldLabel(container, "PERMISSION", "0.06", "0.56");
            AddFieldValue(
                container,
                string.IsNullOrEmpty(kit.Permission)
                    ? "None"
                    : kit.Permission,
                "0.06",
                "0.51"
            );

            AddFieldLabel(container, "IMAGE URL", "0.06", "0.44");
            AddFieldValue(
                container,
                string.IsNullOrEmpty(kit.ImageUrl)
                    ? "None"
                    : kit.ImageUrl,
                "0.06",
                "0.39"
            );

            AddFieldLabel(container, "COOLDOWN", "0.06", "0.32");
            AddFieldValue(
                container,
                $"{kit.Cooldown:0} seconds",
                "0.06",
                "0.27"
            );

            AddButton(
                container,
                UI_ADMIN,
                kit.Enabled ? "DISABLE KIT" : "ENABLE KIT",
                $"modernkits.admin.toggle {kit.Name}",
                "0.43 0.75",
                "0.58 0.81",
                kit.Enabled
                    ? config.SecondaryColor
                    : config.PrimaryColor,
                10
            );

            AddButton(
                container,
                UI_ADMIN,
                kit.OneTime ? "ONE-TIME: ON" : "ONE-TIME: OFF",
                $"modernkits.admin.onetime {kit.Name}",
                "0.60 0.75",
                "0.78 0.81",
                config.CardColor,
                10
            );

            AddButton(
                container,
                UI_ADMIN,
                "CAPTURE INVENTORY",
                $"modernkits.admin.capture {kit.Name}",
                "0.43 0.65",
                "0.78 0.71",
                config.PrimaryColor,
                11
            );

            AddButton(
                container,
                UI_ADMIN,
                "RESET ALL PLAYER USES",
                $"modernkits.admin.resetuses {kit.Name}",
                "0.43 0.57",
                "0.78 0.63",
                "#7A202B",
                10
            );

            AddText(
                container,
                UI_ADMIN,
                $"ITEMS IN KIT: {kit.Items.Count}",
                "0.43 0.47",
                "0.78 0.52",
                15,
                config.TextColor,
                TextAnchor.MiddleLeft,
                true
            );

            AddText(
                container,
                UI_ADMIN,
                $"MAX USES: {(kit.MaxUses <= 0 ? "UNLIMITED" : kit.MaxUses.ToString())}",
                "0.43 0.41",
                "0.78 0.46",
                12,
                config.MutedTextColor,
                TextAnchor.MiddleLeft
            );

            AddText(
                container,
                UI_ADMIN,
                "Use the chat management commands for precise editing.",
                "0.43 0.31",
                "0.90 0.36",
                11,
                config.MutedTextColor,
                TextAnchor.MiddleLeft
            );

            AddText(
                container,
                UI_ADMIN,
                $"/kitimage {kit.Name} <url>",
                "0.43 0.26",
                "0.90 0.30",
                10,
                config.TextColor,
                TextAnchor.MiddleLeft
            );

            AddText(
                container,
                UI_ADMIN,
                $"/kitdesc {kit.Name} <text>",
                "0.43 0.21",
                "0.90 0.25",
                10,
                config.TextColor,
                TextAnchor.MiddleLeft
            );

            AddText(
                container,
                UI_ADMIN,
                $"/kitpermission {kit.Name} <permission>",
                "0.43 0.16",
                "0.90 0.20",
                10,
                config.TextColor,
                TextAnchor.MiddleLeft
            );

            CuiHelper.AddUi(player, container);
        }

        private void AddFieldLabel(
            CuiElementContainer container,
            string text,
            string x,
            string y)
        {
            float fy = float.Parse(y, CultureInfo.InvariantCulture);

            AddText(
                container,
                UI_ADMIN,
                text,
                $"{x} {y}",
                $"0.38 {(fy + 0.035f).ToString(CultureInfo.InvariantCulture)}",
                10,
                config.MutedTextColor,
                TextAnchor.MiddleLeft,
                true
            );
        }

        private void AddFieldValue(
            CuiElementContainer container,
            string text,
            string x,
            string y)
        {
            float fy = float.Parse(y, CultureInfo.InvariantCulture);

            AddText(
                container,
                UI_ADMIN,
                text,
                $"{x} {y}",
                $"0.38 {(fy + 0.045f).ToString(CultureInfo.InvariantCulture)}",
                12,
                config.TextColor,
                TextAnchor.MiddleLeft
            );
        }

        #endregion

        #region Inventory Capture

        private List<KitItem> CaptureInventory(BasePlayer player)
        {
            var items = new List<KitItem>();

            CaptureContainer(
                player.inventory.containerMain,
                "main",
                items
            );

            CaptureContainer(
                player.inventory.containerBelt,
                "belt",
                items
            );

            CaptureContainer(
                player.inventory.containerWear,
                "wear",
                items
            );

            return items;
        }

        private void CaptureContainer(
            ItemContainer container,
            string containerName,
            List<KitItem> output)
        {
            if (container == null || container.itemList == null)
                return;

            foreach (var item in container.itemList)
            {
                if (item == null || item.info == null)
                    continue;

                var saved = new KitItem
                {
                    ShortName = item.info.shortname,
                    Amount = item.amount,
                    Skin = item.skin,
                    Condition = item.hasCondition
                        ? item.condition
                        : -1f,
                    Container = containerName,
                    Slot = item.position,
                    CustomName = item.name
                };

                var entity = item.GetHeldEntity();

                if (entity != null)
                {
                    var projectile = entity.GetComponent<BaseProjectile>();

                    if (projectile != null)
                    {
                        saved.Ammo =
                            projectile.primaryMagazine.contents;

                        if (projectile.primaryMagazine.ammoType != null)
                            saved.AmmoType =
                                projectile.primaryMagazine.ammoType.shortname;
                    }
                }

                output.Add(saved);
            }
        }

        #endregion

        #region Helpers

        private string CleanName(string name)
        {
            if (string.IsNullOrEmpty(name))
                return "Kit";

            name = name.Trim();

            foreach (char c in new[] { '/', '\\', '"', '\'' })
                name = name.Replace(c.ToString(), "");

            return name.Length > 32
                ? name.Substring(0, 32)
                : name;
        }

        private void AddText(
            CuiElementContainer container,
            string parent,
            string text,
            string anchorMin,
            string anchorMax,
            int fontSize,
            string color,
            TextAnchor alignment,
            bool bold = false)
        {
            container.Add(new CuiLabel
            {
                Text = new CuiTextComponent
                {
                    Text = text,
                    FontSize = fontSize,
                    Color = Color(color),
                    Align = alignment,
                    Font = bold
                        ? "robotocondensed-bold.ttf"
                        : "robotocondensed-regular.ttf"
                },
                RectTransform = new CuiRectTransformComponent
                {
                    AnchorMin = anchorMin,
                    AnchorMax = anchorMax
                }
            }, parent);
        }

        private void AddButton(
            CuiElementContainer container,
            string parent,
            string text,
            string command,
            string anchorMin,
            string anchorMax,
            string color,
            int fontSize)
        {
            container.Add(new CuiButton
            {
                Button = new CuiButtonComponent
                {
                    Color = Color(color),
                    Command = command,
                    Close = ""
                },
                Text = new CuiTextComponent
                {
                    Text = text,
                    FontSize = fontSize,
                    Align = TextAnchor.MiddleCenter,
                    Color = Color(config.TextColor)
                },
                RectTransform = new CuiRectTransformComponent
                {
                    AnchorMin = anchorMin,
                    AnchorMax = anchorMax
                }
            }, parent);
        }

        #endregion

        #region Chat Management Commands

        [ChatCommand("kitcreate")]
        private void CmdCreate(
            BasePlayer player,
            string command,
            string[] args)
        {
            if (!IsAdmin(player))
                return;

            if (args.Length == 0)
            {
                player.ChatMessage("Usage: /kitcreate <name>");
                return;
            }

            string name = CleanName(string.Join(" ", args));

            if (data.Kits.ContainsKey(name))
            {
                player.ChatMessage("That kit already exists.");
                return;
            }

            var kit = new KitData
            {
                Name = name,
                Description = "New kit",
                Cooldown = 3600,
                Order = data.Kits.Count,
                Items = CaptureInventory(player)
            };

            data.Kits[name] = kit;

            SaveData();

            player.ChatMessage(
                $"Created kit <color=#1688FF>{name}</color> with {kit.Items.Count} items."
            );
        }

        [ChatCommand("kitdelete")]
        private void CmdDelete(
            BasePlayer player,
            string command,
            string[] args)
        {
            if (!IsAdmin(player))
                return;

            if (args.Length == 0)
            {
                player.ChatMessage("Usage: /kitdelete <name>");
                return;
            }

            string name = string.Join(" ", args);

            if (data.Kits.Remove(name))
            {
                SaveData();

                player.ChatMessage(
                    $"Deleted kit <color=#1688FF>{name}</color>."
                );
            }
        }

        [ChatCommand("kitcapture")]
        private void CmdCapture(
            BasePlayer player,
            string command,
            string[] args)
        {
            if (!IsAdmin(player))
                return;

            if (args.Length == 0)
            {
                player.ChatMessage("Usage: /kitcapture <name>");
                return;
            }

            string name = string.Join(" ", args);

            if (!data.Kits.TryGetValue(name, out var kit))
            {
                player.ChatMessage("Kit not found.");
                return;
            }

            kit.Items = CaptureInventory(player);

            SaveData();

            player.ChatMessage(
                $"Updated <color=#1688FF>{name}</color> with {kit.Items.Count} items."
            );
        }

        [ChatCommand("kitcooldown")]
        private void CmdCooldown(
            BasePlayer player,
            string command,
            string[] args)
        {
            if (!IsAdmin(player))
                return;

            if (args.Length < 2)
            {
                player.ChatMessage("Usage: /kitcooldown <name> <seconds>");
                return;
            }

            if (!data.Kits.TryGetValue(args[0], out var kit))
            {
                player.ChatMessage("Kit not found.");
                return;
            }

            if (!float.TryParse(
                    args[1],
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out var cooldown))
            {
                player.ChatMessage("Invalid cooldown.");
                return;
            }

            kit.Cooldown = Math.Max(0, cooldown);

            SaveData();

            player.ChatMessage(
                $"Cooldown for {kit.Name}: {kit.Cooldown:0} seconds."
            );
        }

        [ChatCommand("kitimage")]
        private void CmdImage(
            BasePlayer player,
            string command,
            string[] args)
        {
            if (!IsAdmin(player))
                return;

            if (args.Length < 2)
            {
                player.ChatMessage("Usage: /kitimage <name> <url>");
                return;
            }

            string name = args[0];

            if (!data.Kits.TryGetValue(name, out var kit))
            {
                player.ChatMessage("Kit not found.");
                return;
            }

            kit.ImageUrl = string.Join(" ", args.Skip(1));

            SaveData();

            player.ChatMessage(
                $"Image URL updated for <color=#1688FF>{name}</color>."
            );
        }

        [ChatCommand("kitdesc")]
        private void CmdDescription(
            BasePlayer player,
            string command,
            string[] args)
        {
            if (!IsAdmin(player))
                return;

            if (args.Length < 2)
            {
                player.ChatMessage("Usage: /kitdesc <name> <description>");
                return;
            }

            string name = args[0];

            if (!data.Kits.TryGetValue(name, out var kit))
            {
                player.ChatMessage("Kit not found.");
                return;
            }

            kit.Description = string.Join(" ", args.Skip(1));

            SaveData();

            player.ChatMessage("Description updated.");
        }

        [ChatCommand("kitpermission")]
        private void CmdPermission(
            BasePlayer player,
            string command,
            string[] args)
        {
            if (!IsAdmin(player))
                return;

            if (args.Length < 2)
            {
                player.ChatMessage(
                    "Usage: /kitpermission <name> <permission>"
                );

                return;
            }

            string name = args[0];

            if (!data.Kits.TryGetValue(name, out var kit))
            {
                player.ChatMessage("Kit not found.");
                return;
            }

            kit.Permission = args[1].ToLowerInvariant();

            permission.RegisterPermission(kit.Permission, this);

            SaveData();

            player.ChatMessage(
                $"Permission set to {kit.Permission}."
            );
        }

        #endregion
    }
}
