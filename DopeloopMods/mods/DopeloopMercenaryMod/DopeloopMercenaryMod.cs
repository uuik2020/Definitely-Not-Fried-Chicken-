using System;
using System.Collections.Generic;
using System.Globalization;
using Il2Cpp;
using Il2CppProgression;
using MelonLoader;
using UnityEngine;
using UnityEngine.SceneManagement;

[assembly: MelonInfo(typeof(DopeloopMercMod.DopeloopMercenaryMod), "DopeLoop Mercenaries", "1.1.0", "DopeLoop Mods")]
[assembly: MelonGame("Dope Games", "DNFC")]

namespace DopeloopMercMod
{
    /// <summary>
    /// Adds an in-game mercenary camp with several equipment tiers. Mercenaries
    /// are real CharacterGuard employees so they use the game's own combat,
    /// equipment and save/load systems. Their FirstName starts with a marker,
    /// which lets the mod count them across saves.
    /// </summary>
    public sealed class DopeloopMercenaryMod : MelonMod
    {
        private const int MaxMercenaries = 16;
        private const string MercenaryNamePrefix = "佣兵";
        private const float RefreshInterval = 0.25f;

        private sealed class MercenaryTier
        {
            public string Name;
            public int PriceCents;
            public string[] Equipment;
            public string EquipmentText;
        }

        private static readonly MercenaryTier[] Tiers =
        {
            new MercenaryTier
            {
                Name = "手枪佣兵",
                PriceCents = 10000,
                Equipment = new[] { "CharacterItemGunHandGun" },
                EquipmentText = "手枪"
            },
            new MercenaryTier
            {
                Name = "霰弹枪佣兵",
                PriceCents = 30000,
                Equipment = new[]
                {
                    "CharacterItemGunShotgunPumpAction",
                    "CharacterItemCamoHelmet",
                    "CharacterItemCamoArmour"
                },
                EquipmentText = "泵式霰弹枪 · 迷彩头盔 · 迷彩盔甲"
            },
            new MercenaryTier
            {
                Name = "步枪佣兵",
                PriceCents = 60000,
                Equipment = new[]
                {
                    "CharacterItemGunAssaultRifleAK47",
                    "CharacterItemRiotHelmet",
                    "CharacterItemSuitRiot"
                },
                EquipmentText = "AK-47 · 防暴头盔 · 防暴装备"
            },
            new MercenaryTier
            {
                Name = "重装佣兵",
                PriceCents = 100000,
                Equipment = new[]
                {
                    "CharacterItemGunAssaultRifleM4",
                    "CharacterItemBlastHelmet",
                    "CharacterItemSuitBlast"
                },
                EquipmentText = "M4 突击步枪 · 防爆头盔 · 防爆盔甲"
            }
        };

        private string _sceneName = "";
        private bool _panelOpen;
        private bool _busy;
        private int _selectedTierIndex;
        private int _mercCount;
        private int _balanceCents;
        private bool _hasTargetPlot;
        private bool _loggedInitialState;
        private bool _testFundsApplied;
        private float _nextRefreshAt;

        private readonly Dictionary<int, int> _baseMaxByPlot = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _lastMercCountByPlot = new Dictionary<int, int>();

        private string _status = "";
        private float _statusUntil;
        private bool _statusIsError;

        private bool _stylesReady;
        private Texture2D _panelTexture;
        private Texture2D _rowTexture;
        private Texture2D _rowSelectedTexture;
        private Texture2D _buttonTexture;
        private Texture2D _buttonHoverTexture;
        private Texture2D _buttonActiveTexture;
        private Texture2D _accentTexture;
        private GUIStyle _titleStyle;
        private GUIStyle _subtitleStyle;
        private GUIStyle _countStyle;
        private GUIStyle _noteStyle;
        private GUIStyle _buttonStyle;
        private GUIStyle _smallButtonStyle;
        private GUIStyle _tierStyle;
        private GUIStyle _tierSelectedStyle;
        private GUIStyle _statusStyle;

        public override void OnInitializeMelon()
        {
            MelonLogger.Msg("DopeLoop Mercenaries 1.1.0 loaded. F9 opens the mercenary camp.");
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            SetScene(sceneName);
        }

        public override void OnSceneWasInitialized(int buildIndex, string sceneName)
        {
            SetScene(sceneName);
        }

        private void SetScene(string sceneName)
        {
            _sceneName = sceneName ?? "";
            if (_sceneName != "CityGameplay")
            {
                _panelOpen = false;
                _busy = false;
                _mercCount = 0;
                _hasTargetPlot = false;
                _baseMaxByPlot.Clear();
                _lastMercCountByPlot.Clear();
                _loggedInitialState = false;
            }
            _nextRefreshAt = 0f;
        }

        public override void OnGUI()
        {
            if (!IsGameplayReady()) return;

            EnsureStyles();
            HandleKeyboard();

            float now = Time.realtimeSinceStartup;
            if (now >= _nextRefreshAt || _panelOpen)
            {
                RefreshState();
                _nextRefreshAt = now + RefreshInterval;
            }

            float scale = Mathf.Max(0.5f, Screen.height / 1080f);
            float virtualWidth = Screen.width / scale;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            GUI.depth = 0;

            if (_panelOpen)
            {
                Color old = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, 0.58f);
                GUI.DrawTexture(new Rect(0f, 0f, virtualWidth, 1080f), Texture2D.whiteTexture);
                GUI.color = old;
            }

            DrawToolbar(virtualWidth);

            if (_panelOpen)
            {
                DrawPanel(virtualWidth);
            }
        }

        private bool IsGameplayReady()
        {
            string scene = _sceneName;
            try
            {
                string active = SceneManager.GetActiveScene().name;
                if (!string.IsNullOrEmpty(active)) scene = active;
            }
            catch
            {
            }
            if (scene != "CityGameplay") return false;

            try
            {
                GameSaveHandler handler = GameSaveHandler.Instance;
                if (handler == null) return false;
                if (handler.IsLoading || handler.IsInitialising || handler.IsPostInitialising) return false;
            }
            catch
            {
                return false;
            }
            return true;
        }

        private void HandleKeyboard()
        {
            Event ev = Event.current;
            if (ev == null || ev.type != EventType.KeyDown) return;

            if (ev.keyCode == KeyCode.F9)
            {
                TogglePanel();
                ev.Use();
            }
            else if (ev.keyCode == KeyCode.Escape && _panelOpen)
            {
                _panelOpen = false;
                ev.Use();
            }
        }

        private void TogglePanel()
        {
            _panelOpen = !_panelOpen;
            if (_panelOpen)
            {
                _nextRefreshAt = 0f;
                _status = "";
            }
        }

        // ------------------------------------------------------------------
        // Styles
        // ------------------------------------------------------------------

        private void EnsureStyles()
        {
            if (_stylesReady) return;
            _stylesReady = true;

            _panelTexture = MakeTexture(new Color(0.055f, 0.063f, 0.086f, 0.985f));
            _rowTexture = MakeTexture(new Color(0.12f, 0.135f, 0.175f, 1f));
            _rowSelectedTexture = MakeTexture(new Color(0.34f, 0.24f, 0.09f, 1f));
            _buttonTexture = MakeTexture(new Color(0.16f, 0.18f, 0.235f, 1f));
            _buttonHoverTexture = MakeTexture(new Color(0.23f, 0.26f, 0.34f, 1f));
            _buttonActiveTexture = MakeTexture(new Color(0.75f, 0.51f, 0.19f, 1f));
            _accentTexture = MakeTexture(new Color(1f, 0.69f, 0.25f, 1f));

            _titleStyle = NewTextStyle(24, FontStyle.Bold, TextAnchor.MiddleLeft);
            _titleStyle.normal.textColor = new Color(1f, 0.95f, 0.85f, 1f);

            _subtitleStyle = NewTextStyle(16, FontStyle.Normal, TextAnchor.MiddleLeft);
            _subtitleStyle.normal.textColor = new Color(0.82f, 0.86f, 0.92f, 1f);

            _countStyle = NewTextStyle(24, FontStyle.Bold, TextAnchor.MiddleLeft);
            _countStyle.normal.textColor = new Color(1f, 0.81f, 0.43f, 1f);

            _noteStyle = NewTextStyle(14, FontStyle.Normal, TextAnchor.UpperLeft);
            _noteStyle.normal.textColor = new Color(0.67f, 0.72f, 0.80f, 1f);
            _noteStyle.wordWrap = true;

            _statusStyle = NewTextStyle(16, FontStyle.Normal, TextAnchor.MiddleLeft);
            _statusStyle.normal.textColor = new Color(0.72f, 0.90f, 0.74f, 1f);

            _buttonStyle = NewTextStyle(17, FontStyle.Bold, TextAnchor.MiddleCenter);
            ConfigureButtonStates(_buttonStyle);
            _buttonStyle.padding = new RectOffset(10, 10, 4, 4);

            _smallButtonStyle = NewTextStyle(14, FontStyle.Normal, TextAnchor.MiddleCenter);
            ConfigureButtonStates(_smallButtonStyle);
            _smallButtonStyle.padding = new RectOffset(6, 6, 2, 2);

            _tierStyle = NewTextStyle(16, FontStyle.Normal, TextAnchor.MiddleLeft);
            _tierStyle.normal.background = _rowTexture;
            _tierStyle.hover.background = _buttonHoverTexture;
            _tierStyle.active.background = _buttonActiveTexture;
            _tierStyle.normal.textColor = new Color(0.95f, 0.96f, 0.98f, 1f);
            _tierStyle.hover.textColor = Color.white;
            _tierStyle.active.textColor = Color.white;
            _tierStyle.padding = new RectOffset(16, 12, 0, 0);

            _tierSelectedStyle = new GUIStyle(_tierStyle);
            _tierSelectedStyle.normal.background = _rowSelectedTexture;
            _tierSelectedStyle.hover.background = _rowSelectedTexture;
            _tierSelectedStyle.normal.textColor = new Color(1f, 0.83f, 0.47f, 1f);
            _tierSelectedStyle.hover.textColor = new Color(1f, 0.88f, 0.55f, 1f);
        }

        private GUIStyle NewTextStyle(int size, FontStyle fontStyle, TextAnchor alignment)
        {
            GUIStyle style = new GUIStyle();
            style.fontSize = size;
            style.fontStyle = fontStyle;
            style.alignment = alignment;
            style.wordWrap = false;
            return style;
        }

        private void ConfigureButtonStates(GUIStyle style)
        {
            style.normal.background = _buttonTexture;
            style.hover.background = _buttonHoverTexture;
            style.active.background = _buttonActiveTexture;
            style.focused.background = _buttonTexture;
            style.normal.textColor = new Color(0.96f, 0.97f, 1f, 1f);
            style.hover.textColor = Color.white;
            style.active.textColor = new Color(0.08f, 0.07f, 0.05f, 1f);
            style.focused.textColor = Color.white;
        }

        private static Texture2D MakeTexture(Color color)
        {
            Texture2D texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            texture.hideFlags = HideFlags.HideAndDontSave;
            texture.SetPixel(0, 0, color);
            texture.Apply();
            return texture;
        }

        // ------------------------------------------------------------------
        // UI
        // ------------------------------------------------------------------

        private void DrawToolbar(float virtualWidth)
        {
            // The save-point mod uses a 326px bar centred on the top bar. Sit
            // immediately to its right so the two mods do not overlap.
            float x = virtualWidth * 0.5f + 171f;
            const float y = 6f;
            Rect bar = new Rect(x, y, 158f, 50f);
            GUI.DrawTexture(bar, _panelTexture);
            GUI.DrawTexture(new Rect(bar.x, bar.y, 3f, bar.height), _accentTexture);

            string label = _mercCount > 0 ? "雇佣佣兵 " + _mercCount + "/" + MaxMercenaries : "雇佣佣兵";
            if (GUI.Button(new Rect(bar.x + 8f, bar.y + 7f, 142f, 36f), label, _buttonStyle))
            {
                TogglePanel();
            }
        }

        private void DrawPanel(float virtualWidth)
        {
            const float width = 760f;
            const float height = 590f;
            float x = (virtualWidth - width) * 0.5f;
            float y = (1080f - height) * 0.5f;
            MercenaryTier selectedTier = Tiers[_selectedTierIndex];

            GUI.DrawTexture(new Rect(x, y, width, height), _panelTexture);
            GUI.DrawTexture(new Rect(x, y, width, 3f), _accentTexture);

            GUI.Label(new Rect(x + 24f, y + 16f, width - 80f, 34f), "雇佣佣兵", _titleStyle);

            if (GUI.Button(new Rect(x + width - 58f, y + 16f, 34f, 34f), "×", _smallButtonStyle))
            {
                _panelOpen = false;
                return;
            }

            GUI.Label(new Rect(x + 24f, y + 66f, 310f, 36f),
                "已雇佣: " + _mercCount + " / " + MaxMercenaries, _countStyle);
            GUI.Label(new Rect(x + width - 266f, y + 70f, 242f, 30f),
                "余额: " + FormatMoney(_balanceCents), _subtitleStyle);

            GUI.DrawTexture(new Rect(x + 24f, y + 108f, width - 48f, 1f), _rowTexture);

            GUI.Label(new Rect(x + 24f, y + 120f, width - 48f, 28f),
                "选择装备方案（价格不同，装备不同；最多同时拥有 16 名佣兵）：", _subtitleStyle);

            const float tierTop = 154f;
            const float tierHeight = 46f;
            const float tierGap = 6f;
            for (int i = 0; i < Tiers.Length; i++)
            {
                MercenaryTier tier = Tiers[i];
                bool selected = i == _selectedTierIndex;
                string label = tier.Name + "      " + FormatMoney(tier.PriceCents) + "      " + tier.EquipmentText;
                Rect row = new Rect(x + 22f, y + tierTop + i * (tierHeight + tierGap), width - 44f, tierHeight);
                if (GUI.Button(row, label, selected ? _tierSelectedStyle : _tierStyle))
                {
                    _selectedTierIndex = i;
                    _status = "";
                    selectedTier = tier;
                }
            }

            float tierBottom = tierTop + Tiers.Length * (tierHeight + tierGap) - tierGap;

            GUI.DrawTexture(new Rect(x + 24f, y + tierBottom + 11f, width - 48f, 1f), _rowTexture);

            int remain = Mathf.Max(0, MaxMercenaries - _mercCount);
            int affordable = selectedTier.PriceCents > 0 ? Mathf.Max(0, _balanceCents / selectedTier.PriceCents) : 0;
            int bulkCount = Mathf.Min(remain, affordable);
            bool anySlot = remain > 0;
            bool canAffordOne = _balanceCents >= selectedTier.PriceCents;
            bool canHireOne = anySlot && canAffordOne && _hasTargetPlot && !_busy;
            bool canBulk = bulkCount > 0 && _hasTargetPlot && !_busy;

            GUI.Label(new Rect(x + 24f, y + tierBottom + 20f, width - 48f, 30f),
                "已选方案：" + selectedTier.Name + "  ·  " + selectedTier.EquipmentText, _subtitleStyle);

            float actionY = y + tierBottom + 56f;
            GUI.enabled = canHireOne;
            if (GUI.Button(new Rect(x + 24f, actionY, 238f, 44f),
                    "雇佣 1 名  -" + FormatMoney(selectedTier.PriceCents), _buttonStyle))
            {
                HireMercenaries(1, selectedTier);
            }
            GUI.enabled = canBulk;
            if (GUI.Button(new Rect(x + 274f, actionY, 250f, 44f),
                    "雇满至上限  -" + FormatMoney(bulkCount * selectedTier.PriceCents), _buttonStyle))
            {
                HireMercenaries(bulkCount, selectedTier);
            }
            GUI.enabled = true;

            string hint;
            bool error = false;
            if (!string.IsNullOrEmpty(_status) && Time.realtimeSinceStartup < _statusUntil)
            {
                hint = _status;
                error = _statusIsError;
            }
            else if (!_hasTargetPlot)
            {
                hint = "未找到可雇佣的已购地产。";
                error = true;
            }
            else if (_mercCount >= MaxMercenaries)
            {
                hint = "已达到 16 名佣兵上限。";
                error = false;
            }
            else if (_balanceCents < selectedTier.PriceCents)
            {
                hint = "余额不足：雇佣 1 名" + selectedTier.Name + "需要 " + FormatMoney(selectedTier.PriceCents) + "。";
                error = true;
            }
            else
            {
                hint = "点击上方按钮雇佣 " + selectedTier.Name + "。";
            }

            Color oldColor = _statusStyle.normal.textColor;
            _statusStyle.normal.textColor = error ? new Color(1f, 0.56f, 0.48f, 1f) : new Color(0.72f, 0.90f, 0.74f, 1f);
            GUI.Label(new Rect(x + 24f, actionY + 50f, width - 48f, 28f), hint, _statusStyle);
            _statusStyle.normal.textColor = oldColor;

            GUI.Label(new Rect(x + 24f, actionY + 82f, width - 48f, 46f),
                "佣兵会出现在普通守卫列表中，按普通守卫的标准领取每日工资。\n每个佣兵额外增加 1 个雇员容量，普通雇员容量不变；佣兵死亡或解雇后收回容量并腾出名额。", _noteStyle);

            if (GUI.Button(new Rect(x + width - 130f, y + height - 46f, 106f, 34f), "关闭", _buttonStyle))
            {
                _panelOpen = false;
            }

#if MERC_TEST_FUNDS
            GUI.Label(new Rect(x + 24f, y + height - 44f, 480f, 28f),
                "[TEST BUILD: 已注入测试资金]", _statusStyle);
#endif
        }

        private static string FormatMoney(int cents)
        {
            double value = cents / 100.0;
            return value < 0
                ? "-$" + Math.Abs(value).ToString("0.00", CultureInfo.InvariantCulture)
                : "$" + value.ToString("0.00", CultureInfo.InvariantCulture);
        }

        private void SetStatus(string text, bool isError)
        {
            _status = text;
            _statusIsError = isError;
            _statusUntil = Time.realtimeSinceStartup + 8f;
        }

        // ------------------------------------------------------------------
        // Mercenary bookkeeping
        // ------------------------------------------------------------------

        private void RefreshState()
        {
            try
            {
                int totalMercs = 0;
                var plots = Plots_Coordinator.PurchasedPlots;
                if (plots != null)
                {
                    for (int i = 0; i < plots.Count; i++)
                    {
                        Plot plot = plots[i];
                        if (plot == null) continue;
                        int plotNumber = plot.PlotNumber;
                        int mercsAtPlot = CountMercsAtPlot(plot);
                        totalMercs += mercsAtPlot;
                        ReconcilePlotMaximum(plotNumber, plot, mercsAtPlot);
                    }
                }

                _mercCount = totalMercs;
                _balanceCents = BankManager.BankBalance;
                _hasTargetPlot = FindTargetPlot() != null;

#if MERC_TEST_FUNDS
                if (!_testFundsApplied && _hasTargetPlot)
                {
                    _testFundsApplied = true;
                    BankManager.AdjustBankBalance(5000000);
                    _balanceCents = BankManager.BankBalance;
                    MelonLogger.Msg("TEST FUNDS injected: balanceCents=" + _balanceCents);
                }
#endif

                if (!_loggedInitialState)
                {
                    _loggedInitialState = true;
                    MelonLogger.Msg("Mercenary state: count=" + _mercCount + ", balanceCents=" + _balanceCents +
                                    ", hasTargetPlot=" + _hasTargetPlot);
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Error("Failed to refresh mercenary state: " + ex);
            }
        }

        private void ReconcilePlotMaximum(int plotNumber, Plot plot, int mercsAtPlot)
        {
            int baseMax;
            if (!_baseMaxByPlot.TryGetValue(plotNumber, out baseMax))
            {
                baseMax = plot.MaxEmployees - mercsAtPlot;
                if (baseMax < 0) baseMax = 0;
                _baseMaxByPlot[plotNumber] = baseMax;
                _lastMercCountByPlot[plotNumber] = mercsAtPlot;
                int desired = baseMax + mercsAtPlot;
                if (plot.MaxEmployees != desired) plot.MaxEmployees = desired;
                return;
            }

            int lastCount = _lastMercCountByPlot[plotNumber];
            int expectedMax = baseMax + lastCount;
            if (plot.MaxEmployees != expectedMax)
            {
                // Something else changed the employee cap (for example a
                // facility upgrade). Re-anchor so we preserve that change.
                baseMax = plot.MaxEmployees - lastCount;
                if (baseMax < 0) baseMax = 0;
                _baseMaxByPlot[plotNumber] = baseMax;
            }

            if (mercsAtPlot != lastCount)
            {
                plot.MaxEmployees = baseMax + mercsAtPlot;
                _lastMercCountByPlot[plotNumber] = mercsAtPlot;
            }
        }

        private static int CountMercsAtPlot(Plot plot)
        {
            try
            {
                if (plot == null || plot.PlotFacilityLogistics == null) return 0;
                CharacterLogistics logistics = plot.PlotFacilityLogistics.CharacterLogistics;
                if (logistics == null) return 0;
                var byType = logistics.EmployeesByType;
                if (byType == null) return 0;

                Il2CppSystem.Collections.Generic.List<CharacterEmployee> guards;
                if (!byType.TryGetValue(EmployeeType.Guard, out guards) || guards == null) return 0;

                int count = 0;
                for (int i = 0; i < guards.Count; i++)
                {
                    CharacterEmployee guard = guards[i];
                    if (guard == null || guard.IsDead || guard.isFired) continue;
                    if (IsMercenaryName(guard.FirstName)) count++;
                }
                return count;
            }
            catch (Exception ex)
            {
                MelonLogger.Error("Failed to count mercenaries at plot: " + ex.Message);
                return 0;
            }
        }

        private static bool IsMercenaryName(string firstName)
        {
            return !string.IsNullOrEmpty(firstName) &&
                   firstName.StartsWith(MercenaryNamePrefix, StringComparison.Ordinal);
        }

        private static Plot FindTargetPlot()
        {
            try
            {
                Plot selected = Plots_Coordinator.GetPlotByPlotNumber(UIVariablesContainer.PlotNumberSelected);
                if (IsPlotUsable(selected)) return selected;

                var plots = Plots_Coordinator.PurchasedPlots;
                if (plots != null)
                {
                    for (int i = 0; i < plots.Count; i++)
                    {
                        if (IsPlotUsable(plots[i])) return plots[i];
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        private static bool IsPlotUsable(Plot plot)
        {
            return plot != null && plot.Purchased && plot.PlotFacilityLogistics != null &&
                   plot.WorkerSpawningPosition != null;
        }

        private static HashSet<string> GetGuardIds(Plot plot)
        {
            HashSet<string> ids = new HashSet<string>();
            if (plot == null || plot.PlotFacilityLogistics == null || plot.PlotFacilityLogistics.CharacterLogistics == null)
                return ids;

            var byType = plot.PlotFacilityLogistics.CharacterLogistics.EmployeesByType;
            if (byType == null) return ids;
            Il2CppSystem.Collections.Generic.List<CharacterEmployee> guards;
            if (!byType.TryGetValue(EmployeeType.Guard, out guards) || guards == null) return ids;

            for (int i = 0; i < guards.Count; i++)
            {
                CharacterEmployee guard = guards[i];
                if (guard != null && !string.IsNullOrEmpty(guard.Id)) ids.Add(guard.Id);
            }
            return ids;
        }

        private static CharacterEmployee FindNewGuard(Plot plot, HashSet<string> idsBefore)
        {
            if (plot == null || plot.PlotFacilityLogistics == null || plot.PlotFacilityLogistics.CharacterLogistics == null)
                return null;
            var byType = plot.PlotFacilityLogistics.CharacterLogistics.EmployeesByType;
            if (byType == null) return null;
            Il2CppSystem.Collections.Generic.List<CharacterEmployee> guards;
            if (!byType.TryGetValue(EmployeeType.Guard, out guards) || guards == null) return null;

            for (int i = guards.Count - 1; i >= 0; i--)
            {
                CharacterEmployee guard = guards[i];
                if (guard == null || string.IsNullOrEmpty(guard.Id)) continue;
                if (!idsBefore.Contains(guard.Id)) return guard;
            }
            return null;
        }

        private static string NextMercenaryName()
        {
            HashSet<string> used = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                var plots = Plots_Coordinator.PurchasedPlots;
                if (plots != null)
                {
                    for (int p = 0; p < plots.Count; p++)
                    {
                        Plot plot = plots[p];
                        if (plot == null || plot.PlotFacilityLogistics == null || plot.PlotFacilityLogistics.CharacterLogistics == null)
                            continue;
                        var byType = plot.PlotFacilityLogistics.CharacterLogistics.EmployeesByType;
                        if (byType == null) continue;
                        Il2CppSystem.Collections.Generic.List<CharacterEmployee> guards;
                        if (!byType.TryGetValue(EmployeeType.Guard, out guards) || guards == null) continue;
                        for (int i = 0; i < guards.Count; i++)
                        {
                            CharacterEmployee guard = guards[i];
                            if (guard == null) continue;
                            if (!string.IsNullOrEmpty(guard.FirstName)) used.Add(guard.FirstName);
                        }
                    }
                }
            }
            catch
            {
            }

            for (int n = 1; n <= 9999; n++)
            {
                string candidate = MercenaryNamePrefix + n.ToString("D2", CultureInfo.InvariantCulture);
                if (!used.Contains(candidate)) return candidate;
            }
            return MercenaryNamePrefix + Guid.NewGuid().ToString("N").Substring(0, 6);
        }

        // ------------------------------------------------------------------
        // Hiring and equipment
        // ------------------------------------------------------------------

        private void HireMercenaries(int requested, MercenaryTier tier)
        {
            if (_busy || requested <= 0) return;
            _busy = true;
            int hired = 0;
            string failure = null;
            string notice = null;

            try
            {
                RefreshState();
                for (int i = 0; i < requested; i++)
                {
                    if (_mercCount >= MaxMercenaries)
                    {
                        failure = "已达到 16 名佣兵上限";
                        break;
                    }
                    if (BankManager.BankBalance < tier.PriceCents)
                    {
                        failure = "余额不足，需要 " + FormatMoney(tier.PriceCents);
                        break;
                    }

                    string note;
                    if (!TryHireOne(tier, out note))
                    {
                        failure = note ?? "雇佣失败";
                        break;
                    }
                    if (!string.IsNullOrEmpty(note)) notice = note;
                    hired++;
                    RefreshState();
                }
            }
            catch (Exception ex)
            {
                failure = ex.Message;
                MelonLogger.Error("Hiring loop failed: " + ex);
            }
            finally
            {
                _busy = false;
                RefreshState();
            }

            if (hired > 0)
            {
                decimal spent = hired * (tier.PriceCents / 100m);
                string message = "已雇佣 " + hired + " 名" + tier.Name + "（-$" +
                                 spent.ToString("0.00", CultureInfo.InvariantCulture) + "）";
                if (!string.IsNullOrEmpty(notice)) message += "；" + notice;
                if (failure != null) message += "；后续未继续: " + failure;
                SetStatus(message, failure != null || notice != null);
            }
            else
            {
                SetStatus(failure ?? "没有雇佣任何佣兵", true);
            }
        }

        private bool TryHireOne(MercenaryTier tier, out string error)
        {
            error = null;
            Plot plot = FindTargetPlot();
            if (plot == null)
            {
                error = "未找到可用的已购地产";
                return false;
            }

            int plotNumber = plot.PlotNumber;
            RefreshState();
            int baseMax;
            if (!_baseMaxByPlot.TryGetValue(plotNumber, out baseMax))
            {
                error = "无法读取雇员容量";
                return false;
            }
            int oldMercsAtPlot = _lastMercCountByPlot[plotNumber];

            if (_mercCount >= MaxMercenaries)
            {
                error = "已达到 16 名佣兵上限";
                return false;
            }
            if (BankManager.BankBalance < tier.PriceCents)
            {
                error = "余额不足，需要 " + FormatMoney(tier.PriceCents);
                return false;
            }

            HashSet<string> idsBefore = GetGuardIds(plot);
            int oldCost = BalancingData.GuardHireCost;
            CharacterEmployee newGuard = null;
            bool renamed = false;
            bool attempted = false;

            try
            {
                // Reserve one extra slot for this mercenary without reducing
                // the normal employee capacity.
                plot.MaxEmployees = baseMax + oldMercsAtPlot + 1;
                BalancingData.GuardHireCost = tier.PriceCents;
                attempted = true;
                plot.HireEmployee(EmployeeType.Guard);

                newGuard = FindNewGuard(plot, idsBefore);
                if (newGuard == null)
                    throw new InvalidOperationException("游戏没有返回新雇佣的守卫");
                string mercName = NextMercenaryName();
                newGuard.FirstName = mercName;
                newGuard.Surname = "";
                renamed = true;

                string equipError;
                if (!EquipTier(newGuard, tier, out equipError))
                {
                    error = "佣兵已雇佣，但装备失败: " + equipError;
                    MelonLogger.Error("Equipment failed for " + mercName + ": " + equipError);
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                MelonLogger.Error("TryHireOne failed: " + ex);
            }
            finally
            {
                if (attempted) BalancingData.GuardHireCost = oldCost;
            }

            int mercsAfter = CountMercsAtPlot(plot);
            if (renamed)
            {
                plot.MaxEmployees = baseMax + mercsAfter;
                _lastMercCountByPlot[plotNumber] = mercsAfter;
                MelonLogger.Msg("Hired " + tier.Name + " '" + newGuard.FirstName + "' at plot " + plotNumber +
                                ". mercsAtPlot=" + mercsAfter + ", baseEmployeeCap=" + baseMax +
                                ", employeeCapNow=" + plot.MaxEmployees +
                                ", balanceCents=" + BankManager.BankBalance);
                return true;
            }

            if (attempted && mercsAfter == oldMercsAtPlot)
            {
                plot.MaxEmployees = baseMax + oldMercsAtPlot;
                _lastMercCountByPlot[plotNumber] = oldMercsAtPlot;
            }
            else if (attempted)
            {
                // A guard exists but could not be marked. Keep an extra slot
                // so normal staff capacity stays intact.
                plot.MaxEmployees = baseMax + mercsAfter + 1;
                _lastMercCountByPlot[plotNumber] = mercsAfter;
                MelonLogger.Error("A guard appears to have been hired but could not be marked as a mercenary.");
            }
            else
            {
                plot.MaxEmployees = baseMax + oldMercsAtPlot;
                _lastMercCountByPlot[plotNumber] = oldMercsAtPlot;
            }
            return false;
        }

        private static bool EquipTier(CharacterEmployee guard, MercenaryTier tier, out string error)
        {
            error = null;
            try
            {
                if (guard == null || guard.CharacterModels == null || guard.CharacterModels.CharacterItemManager == null)
                {
                    error = "找不到角色的装备管理器";
                    return false;
                }
                CharacterItemsList catalog = Singleton<CharacterItemsList>.Instance;
                if (catalog == null || catalog.prefabNameToCharacterItem == null)
                {
                    error = "找不到游戏装备目录";
                    return false;
                }
                foreach (string prefab in tier.Equipment)
                {
                    if (!catalog.prefabNameToCharacterItem.ContainsKey(prefab))
                    {
                        error = "装备不存在: " + prefab;
                        return false;
                    }
                }

                CharacterItemManager manager = guard.CharacterModels.CharacterItemManager;
                int before = manager.characterItems != null ? manager.characterItems.Count : 0;
                foreach (string prefab in tier.Equipment)
                {
                    manager.AddItem(prefab);
                }
                int after = manager.characterItems != null ? manager.characterItems.Count : 0;
                int added = after - before;
                if (added < tier.Equipment.Length)
                {
                    error = "装备只成功添加了 " + added + "/" + tier.Equipment.Length + " 件";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}
