using System;
using System.Collections.Generic;
using System.Globalization;
using Il2Cpp;
using Il2CppProgression;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using UnityEngine;
using UnityEngine.SceneManagement;

[assembly: MelonInfo(typeof(DopeloopToolbox.ToolboxMod), "DopeLoop Toolbox", "1.1.0", "DopeLoop Mods")]
[assembly: MelonGame("Dope Games", "DNFC")]

namespace DopeloopToolbox
{
    /// <summary>
    /// One in-game toolbox covering time controls, batch maintenance, staff
    /// management, attack management, item reference, graphics shortcuts and
    /// simple cheats. All operations call the game's own runtime APIs.
    /// </summary>
    public sealed partial class ToolboxMod : MelonMod
    {
        private const string MercenaryMarker = "佣兵";
        private const float RefreshInterval = 0.25f;
        private const float RuntimeInterval = 0.2f;

        private static readonly string[] TabNames =
        {
            "时间/速度", "批量经营", "批量员工", "袭击管理", "数据百科", "画质性能", "修改器"
        };

        private static readonly EmployeeType[] StaffTypes =
        {
            EmployeeType.Worker, EmployeeType.Guard, EmployeeType.Engineer, EmployeeType.Cleaner
        };

        private static readonly string[] StaffNames = { "工人", "守卫", "工程师", "清洁工" };

        private readonly struct ItemInfo
        {
            public readonly string Prefab;
            public readonly string Name;
            public readonly int CostCents;
            public readonly int Attach;
            public readonly float Strength;

            public ItemInfo(string prefab, string name, int costCents, int attach, float strength)
            {
                Prefab = prefab;
                Name = name;
                CostCents = costCents;
                Attach = attach;
                Strength = strength;
            }
        }

        private string _sceneName = "";
        private bool _panelOpen;
        private int _activeTab;

        // --- runtime state -------------------------------------------------
        private float _nextRefreshAt;
        private float _nextRuntimeUpdateAt;
        private int _balanceCents;
        private bool _hasPlot;
        private int _plotNumber;
        private int _employeeTotal;
        private int _maxEmployees;
        private int _mercenaryCount;
        private readonly int[] _typeCounts = new int[5];
        private readonly int[] _fireableCounts = new int[5];
        private readonly int[] _hireCosts = new int[5];
        private int _attackGroups;
        private int _attackAlive;
        private int _attackTotal;

        // --- player-controlled runtime modules ----------------------------
        private float _productionBoost = 1f;
        private bool _autoRepel;

        // --- UI state -------------------------------------------------------
        private string _status = "";
        private float _statusUntil;
        private bool _statusError;
        private bool _stylesReady;

        private Texture2D _panelTexture;
        private Texture2D _rowTexture;
        private Texture2D _rowAltTexture;
        private Texture2D _rowSelectedTexture;
        private Texture2D _buttonTexture;
        private Texture2D _buttonHoverTexture;
        private Texture2D _buttonActiveTexture;
        private Texture2D _accentTexture;
        private Texture2D _dangerTexture;

        private GUIStyle _titleStyle;
        private GUIStyle _smallTitleStyle;
        private GUIStyle _sectionStyle;
        private GUIStyle _bodyStyle;
        private GUIStyle _bodyRightStyle;
        private GUIStyle _countStyle;
        private GUIStyle _noteStyle;
        private GUIStyle _noteSmallStyle;
        private GUIStyle _cellStyle;
        private GUIStyle _cellDimStyle;
        private GUIStyle _buttonStyle;
        private GUIStyle _smallButtonStyle;
        private GUIStyle _dangerStyle;
        private GUIStyle _tabStyle;
        private GUIStyle _tabSelectedStyle;
        private GUIStyle _selectedButtonStyle;
        private GUIStyle _textFieldStyle;
        private GUIStyle _statusStyle;

        // --- encyclopedia --------------------------------------------------
        private List<ItemInfo> _items;
        private List<ItemInfo> _filteredItems = new List<ItemInfo>();
        private bool _itemsLoaded;
        private string _itemLoadError;
        private string _itemSearch = "";
        private int _itemFilter = -1;
        private int _itemPage;
        private int _lastItemTotalPages = 1;

        // --- cheat tab ------------------------------------------------------
        private string _moneyInput = "1000";

        // -------------------------------------------------------------------
        // Lifecycle
        // -------------------------------------------------------------------

        public override void OnInitializeMelon()
        {
            MelonLogger.Msg("DopeLoop Toolbox 1.1.0 loaded. F10 opens the toolbox.");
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
                _productionBoost = 1f;
                _autoRepel = false;
                _hasPlot = false;
                _items = null;
                _filteredItems.Clear();
                _itemsLoaded = false;
                _itemLoadError = null;
                _itemSearch = "";
                _itemFilter = -1;
                _itemPage = 0;
                _balanceCents = 0;
                _employeeTotal = 0;
                _maxEmployees = 0;
                _attackGroups = 0;
                _attackAlive = 0;
                _attackTotal = 0;
                _mercenaryCount = 0;
                Array.Clear(_typeCounts, 0, _typeCounts.Length);
                Array.Clear(_fireableCounts, 0, _fireableCounts.Length);
                ResetSmartScheduleSession();
            }
            _nextRefreshAt = 0f;
            _nextRuntimeUpdateAt = 0f;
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

        public override void OnUpdate()
        {
            if (_sceneName != "CityGameplay") return;
            float now = Time.realtimeSinceStartup;
            if (now < _nextRuntimeUpdateAt) return;
            _nextRuntimeUpdateAt = now + RuntimeInterval;

            if (!IsGameplayReady()) return;

            if (_productionBoost > 1.0001f)
            {
                try
                {
                    ApplyProductionBoost(_productionBoost);
                }
                catch (Exception ex)
                {
                    MelonLogger.Error("Production boost update failed: " + ex.Message);
                }
            }

            if (_autoRepel)
            {
                try
                {
                    int killed = KillAllAttackers();
                    if (killed > 0)
                    {
                        MelonLogger.Msg("Auto-repel killed " + killed + " attacker(s).");
                        RefreshAttackState();
                    }
                }
                catch (Exception ex)
                {
                    MelonLogger.Error("Auto-repel failed: " + ex.Message);
                }
            }

            try
            {
                UpdateSmartScheduling(now);
            }
            catch (Exception ex)
            {
                MelonLogger.Error("Smart scheduling tick failed: " + ex);
            }
        }

        public override void OnGUI()
        {
            if (!IsGameplayReady()) return;

            EnsureStyles();
            HandleKeyboard();

            float now = Time.realtimeSinceStartup;
            if (now >= _nextRefreshAt)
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

        private void HandleKeyboard()
        {
            Event ev = Event.current;
            if (ev == null || ev.type != EventType.KeyDown) return;

            if (ev.keyCode == KeyCode.F10)
            {
                _panelOpen = !_panelOpen;
                if (_panelOpen)
                {
                    _nextRefreshAt = 0f;
                    _status = "";
                }
                ev.Use();
            }
            else if (ev.keyCode == KeyCode.Escape && _panelOpen)
            {
                _panelOpen = false;
                ev.Use();
            }
#if TOOLBOX_TEST
            else if (ev.keyCode == KeyCode.F11)
            {
                SpawnTestAttackForTesting();
                ev.Use();
            }
            else if (ev.keyCode == KeyCode.F5)
            {
                LogNeedsForTesting();
                ev.Use();
            }
            else if (ev.keyCode == KeyCode.F6)
            {
                LowerOneEmployeesNeedsForTesting();
                ev.Use();
            }
#endif
        }

        private void SetStatus(string text, bool isError = false)
        {
            _status = text ?? "";
            _statusError = isError;
            _statusUntil = Time.realtimeSinceStartup + 9f;
            if (isError)
                MelonLogger.Warning("[Toolbox] " + _status);
            else
                MelonLogger.Msg("[Toolbox] " + _status);
        }

        // -------------------------------------------------------------------
        // Styles
        // -------------------------------------------------------------------

        private void EnsureStyles()
        {
            if (_stylesReady) return;
            _stylesReady = true;

            _panelTexture = MakeTexture(new Color(0.055f, 0.063f, 0.086f, 0.985f));
            _rowTexture = MakeTexture(new Color(0.12f, 0.135f, 0.175f, 1f));
            _rowAltTexture = MakeTexture(new Color(0.09f, 0.103f, 0.136f, 1f));
            _rowSelectedTexture = MakeTexture(new Color(0.34f, 0.24f, 0.09f, 1f));
            _buttonTexture = MakeTexture(new Color(0.16f, 0.18f, 0.235f, 1f));
            _buttonHoverTexture = MakeTexture(new Color(0.23f, 0.26f, 0.34f, 1f));
            _buttonActiveTexture = MakeTexture(new Color(0.75f, 0.51f, 0.19f, 1f));
            _accentTexture = MakeTexture(new Color(1f, 0.69f, 0.25f, 1f));
            _dangerTexture = MakeTexture(new Color(0.32f, 0.12f, 0.12f, 1f));

            _titleStyle = NewTextStyle(24, FontStyle.Bold, TextAnchor.MiddleLeft);
            _titleStyle.normal.textColor = new Color(1f, 0.95f, 0.85f, 1f);

            _smallTitleStyle = NewTextStyle(15, FontStyle.Normal, TextAnchor.MiddleRight);
            _smallTitleStyle.normal.textColor = new Color(0.67f, 0.72f, 0.80f, 1f);

            _sectionStyle = NewTextStyle(19, FontStyle.Bold, TextAnchor.MiddleLeft);
            _sectionStyle.normal.textColor = new Color(1f, 0.81f, 0.43f, 1f);

            _bodyStyle = NewTextStyle(16, FontStyle.Normal, TextAnchor.MiddleLeft);
            _bodyStyle.normal.textColor = new Color(0.92f, 0.94f, 0.97f, 1f);

            _bodyRightStyle = new GUIStyle(_bodyStyle) { alignment = TextAnchor.MiddleRight };

            _countStyle = NewTextStyle(24, FontStyle.Bold, TextAnchor.MiddleLeft);
            _countStyle.normal.textColor = new Color(1f, 0.81f, 0.43f, 1f);

            _noteStyle = NewTextStyle(14, FontStyle.Normal, TextAnchor.UpperLeft);
            _noteStyle.normal.textColor = new Color(0.67f, 0.72f, 0.80f, 1f);
            _noteStyle.wordWrap = true;

            _noteSmallStyle = NewTextStyle(13, FontStyle.Normal, TextAnchor.MiddleLeft);
            _noteSmallStyle.normal.textColor = new Color(0.63f, 0.69f, 0.77f, 1f);

            _cellStyle = NewTextStyle(15, FontStyle.Normal, TextAnchor.MiddleLeft);
            _cellStyle.normal.textColor = new Color(0.94f, 0.96f, 0.99f, 1f);

            _cellDimStyle = NewTextStyle(13, FontStyle.Normal, TextAnchor.MiddleLeft);
            _cellDimStyle.normal.textColor = new Color(0.66f, 0.72f, 0.80f, 1f);

            _statusStyle = NewTextStyle(15, FontStyle.Normal, TextAnchor.MiddleLeft);
            _statusStyle.normal.textColor = new Color(0.72f, 0.90f, 0.74f, 1f);

            _buttonStyle = NewTextStyle(17, FontStyle.Bold, TextAnchor.MiddleCenter);
            ConfigureButtonStates(_buttonStyle, _buttonTexture);
            _buttonStyle.padding = new RectOffset(8, 8, 4, 4);

            _smallButtonStyle = NewTextStyle(15, FontStyle.Bold, TextAnchor.MiddleCenter);
            ConfigureButtonStates(_smallButtonStyle, _buttonTexture);
            _smallButtonStyle.padding = new RectOffset(6, 6, 3, 3);

            _dangerStyle = NewTextStyle(15, FontStyle.Bold, TextAnchor.MiddleCenter);
            _dangerStyle.normal.background = _dangerTexture;
            _dangerStyle.hover.background = _buttonHoverTexture;
            _dangerStyle.active.background = _buttonActiveTexture;
            _dangerStyle.normal.textColor = new Color(1f, 0.75f, 0.70f, 1f);
            _dangerStyle.hover.textColor = Color.white;
            _dangerStyle.active.textColor = new Color(0.08f, 0.07f, 0.05f, 1f);

            _tabStyle = NewTextStyle(16, FontStyle.Bold, TextAnchor.MiddleCenter);
            ConfigureButtonStates(_tabStyle, _rowTexture);
            _tabStyle.padding = new RectOffset(4, 4, 2, 2);

            _tabSelectedStyle = new GUIStyle(_tabStyle);
            _tabSelectedStyle.normal.background = _accentTexture;
            _tabSelectedStyle.hover.background = _accentTexture;
            _tabSelectedStyle.normal.textColor = new Color(0.08f, 0.07f, 0.05f, 1f);
            _tabSelectedStyle.hover.textColor = new Color(0.08f, 0.07f, 0.05f, 1f);

            _selectedButtonStyle = new GUIStyle(_buttonStyle);
            _selectedButtonStyle.normal.background = _accentTexture;
            _selectedButtonStyle.hover.background = _accentTexture;
            _selectedButtonStyle.normal.textColor = new Color(0.08f, 0.07f, 0.05f, 1f);
            _selectedButtonStyle.hover.textColor = new Color(0.08f, 0.07f, 0.05f, 1f);

            _textFieldStyle = new GUIStyle(GUI.skin.textField);
            _textFieldStyle.fontSize = 16;
            _textFieldStyle.alignment = TextAnchor.MiddleLeft;
            _textFieldStyle.normal.background = _rowAltTexture;
            _textFieldStyle.focused.background = _rowTexture;
            _textFieldStyle.normal.textColor = Color.white;
            _textFieldStyle.focused.textColor = Color.white;
            _textFieldStyle.padding = new RectOffset(10, 10, 4, 4);
        }

        private static GUIStyle NewTextStyle(int size, FontStyle fontStyle, TextAnchor alignment)
        {
            GUIStyle style = new GUIStyle();
            style.fontSize = size;
            style.fontStyle = fontStyle;
            style.alignment = alignment;
            style.wordWrap = false;
            return style;
        }

        private void ConfigureButtonStates(GUIStyle style, Texture2D normalTexture)
        {
            style.normal.background = normalTexture;
            style.hover.background = _buttonHoverTexture;
            style.active.background = _buttonActiveTexture;
            style.focused.background = normalTexture;
            style.normal.textColor = new Color(0.96f, 0.97f, 1f, 1f);
            style.hover.textColor = Color.white;
            style.active.textColor = new Color(0.08f, 0.07f, 0.05f, 1f);
            style.focused.textColor = new Color(0.96f, 0.97f, 1f, 1f);
        }

        private static Texture2D MakeTexture(Color color)
        {
            Texture2D texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            texture.hideFlags = HideFlags.HideAndDontSave;
            texture.SetPixel(0, 0, color);
            texture.Apply();
            return texture;
        }

        // -------------------------------------------------------------------
        // Main window
        // -------------------------------------------------------------------

        private void DrawToolbar(float virtualWidth)
        {
            // Save Points sits in the centre (326 wide), Mercenaries to its
            // right. This button takes the free slot to its left.
            float x = virtualWidth * 0.5f - 329f;
            const float y = 6f;
            Rect bar = new Rect(x, y, 158f, 50f);
            GUI.DrawTexture(bar, _panelTexture);
            GUI.DrawTexture(new Rect(bar.x, bar.y, 3f, bar.height), _accentTexture);

            if (GUI.Button(new Rect(bar.x + 8f, bar.y + 7f, 142f, 36f), "游戏修改器", _buttonStyle))
            {
                _panelOpen = !_panelOpen;
                if (_panelOpen)
                {
                    _nextRefreshAt = 0f;
                    _status = "";
                }
            }
        }

        private void DrawPanel(float virtualWidth)
        {
            const float width = 900f;
            const float height = 710f;
            float x = (virtualWidth - width) * 0.5f;
            float y = (1080f - height) * 0.5f;

            GUI.DrawTexture(new Rect(x, y, width, height), _panelTexture);
            GUI.DrawTexture(new Rect(x, y, width, 3f), _accentTexture);

            GUI.Label(new Rect(x + 24f, y + 16f, 480f, 34f), "游戏修改器 & 数据面板", _titleStyle);
            GUI.Label(new Rect(x + width - 388f, y + 22f, 250f, 24f), "DopeLoop Toolbox v1.1.0", _smallTitleStyle);
            if (GUI.Button(new Rect(x + width - 122f, y + 16f, 98f, 34f), "关闭 ×", _smallButtonStyle))
            {
                _panelOpen = false;
                return;
            }

            const float tabsX = 24f;
            const float tabsGap = 4f;
            const float tabsTop = 60f;
            const float tabsHeight = 36f;
            float tabWidth = (width - 2f * tabsX - tabsGap * (TabNames.Length - 1)) / TabNames.Length;
            for (int i = 0; i < TabNames.Length; i++)
            {
                Rect tabRect = new Rect(x + tabsX + i * (tabWidth + tabsGap), y + tabsTop, tabWidth, tabsHeight);
                if (GUI.Button(tabRect, TabNames[i], i == _activeTab ? _tabSelectedStyle : _tabStyle))
                {
                    _activeTab = i;
                }
            }

            Rect content = new Rect(x + 24f, y + 112f, width - 48f, 512f);
            switch (_activeTab)
            {
                case 0: DrawTimeTab(content); break;
                case 1: DrawOpsTab(content); break;
                case 2: DrawStaffTab(content); break;
                case 3: DrawAttackTab(content); break;
                case 4: DrawWikiTab(content); break;
                case 5: DrawGraphicsTab(content); break;
                default: DrawCheatsTab(content); break;
            }

            string statusText;
            bool error;
            if (!string.IsNullOrEmpty(_status) && Time.realtimeSinceStartup < _statusUntil)
            {
                statusText = _status;
                error = _statusError;
            }
            else
            {
                statusText = "F10 开关面板 · Esc 关闭 · 修改立即生效；游戏速度/画质及本 Mod 加速开关只在本次运行有效，金钱与排班等写入存档后保存。";
                error = false;
            }

            Color old = _statusStyle.normal.textColor;
            _statusStyle.normal.textColor = error ? new Color(1f, 0.56f, 0.48f, 1f) : new Color(0.72f, 0.90f, 0.74f, 1f);
            GUI.Label(new Rect(x + 24f, y + height - 74f, width - 48f, 28f), statusText, _statusStyle);
            _statusStyle.normal.textColor = old;

            GUI.Label(new Rect(x + 24f, y + height - 38f, width - 48f, 24f),
                "DopeLoop Toolbox v1.1.0  ·  与存档时间点、雇佣佣兵 Mod 共存  ·  F8 存档 / F9 佣兵 / F10 本面板",
                _noteSmallStyle);
        }

        private void DrawDivider(float x, float y, float width)
        {
            GUI.DrawTexture(new Rect(x, y, width, 1f), _rowTexture);
        }

        // -------------------------------------------------------------------
        // Tab: time / game speed
        // -------------------------------------------------------------------

        private void DrawTimeTab(Rect a)
        {
            float x = a.x;
            float y = a.y;
            float w = a.width;
            float speed = 1f;
            try { speed = TimeManager.TimeMultiplier; } catch { }

            GUI.Label(new Rect(x, y, 300f, 30f), "游戏速度", _sectionStyle);
            GUI.Label(new Rect(x + w - 320f, y + 2f, 320f, 28f), "当前: " + FormatSpeed(speed), _bodyRightStyle);

            string[] labels = { "暂停 0x", "0.5x", "1x", "2x", "4x", "8x" };
            float[] values = { 0f, 0.5f, 1f, 2f, 4f, 8f };
            float gap = 8f;
            float bw = (w - gap * (labels.Length - 1)) / labels.Length;
            for (int i = 0; i < labels.Length; i++)
            {
                bool active = Mathf.Abs(speed - values[i]) < 0.01f;
                if (GUI.Button(new Rect(x + i * (bw + gap), y + 40f, bw, 42f), labels[i], active ? _selectedButtonStyle : _buttonStyle))
                {
                    SetGameSpeed(values[i]);
                }
            }

            GUI.Label(new Rect(x, y + 90f, w, 24f),
                "调整游戏自身的模拟速度（不是画面帧率）。0x 会暂停全部模拟；高倍率也会加快时间流逝。", _noteStyle);

            DrawDivider(x, y + 126f, w);

            float ty = y + 140f;
            int hour = 0, minute = 0, day = 0;
            try
            {
                hour = TimeManager.CurrentHour;
                minute = TimeManager.CurrentMinute;
                day = TimeManager.CurrentDay;
            }
            catch { }

            GUI.Label(new Rect(x, ty, 360f, 30f), "时间 / 昼夜", _sectionStyle);
            GUI.Label(new Rect(x + w - 360f, ty + 2f, 360f, 28f),
                "第 " + day + " 天  ·  " + hour.ToString("00") + ":" + minute.ToString("00"), _bodyRightStyle);

            string[] presetLabels = { "清晨 06:00", "白天 09:00", "中午 12:00", "傍晚 18:00", "深夜 23:00" };
            int[] presetHours = { 6, 9, 12, 18, 23 };
            float pw = (w - gap * (presetLabels.Length - 1)) / presetLabels.Length;
            for (int i = 0; i < presetLabels.Length; i++)
            {
                if (GUI.Button(new Rect(x + i * (pw + gap), ty + 40f, pw, 40f), presetLabels[i], _buttonStyle))
                {
                    SetGameTime(presetHours[i], 0);
                }
            }

            string[] stepLabels = { "-6 小时", "-1 小时", "+1 小时", "+6 小时" };
            int[] stepValues = { -6, -1, 1, 6 };
            float sw = (w - gap * (stepLabels.Length - 1)) / stepLabels.Length;
            for (int i = 0; i < stepLabels.Length; i++)
            {
                if (GUI.Button(new Rect(x + i * (sw + gap), ty + 90f, sw, 40f), stepLabels[i], _buttonStyle))
                {
                    StepGameTime(stepValues[i]);
                }
            }

            GUI.Label(new Rect(x, ty + 142f, w, 44f),
                "使用游戏自带的 time 命令逻辑修改时刻并刷新 HUD。这里只调整当天的时刻（步进会按 24 小时回绕），不会直接增加或减少日期；要跨天请让时间自然走到 00:00。", _noteStyle);
        }

        private void SetGameSpeed(float value)
        {
            try
            {
                TimeManager.TimeMultiplier = value;
                SetStatus("游戏速度已设为 " + FormatSpeed(value) + "。");
            }
            catch (Exception ex)
            {
                SetStatus("设置游戏速度失败: " + ex.Message, true);
            }
        }

        private void SetGameTime(int hour, int minute)
        {
            try
            {
                hour = ((hour % 24) + 24) % 24;
                minute = ((minute % 60) + 60) % 60;
                CommandsTime.Time(hour.ToString("00") + ":" + minute.ToString("00"));
                SetStatus("时间已设为 " + hour.ToString("00") + ":" + minute.ToString("00") + "（当天，不改变日期）。");
            }
            catch (Exception ex)
            {
                SetStatus("设置时间失败: " + ex.Message, true);
            }
        }

        private void StepGameTime(int hours)
        {
            try
            {
                int h = ((TimeManager.CurrentHour + hours) % 24 + 24) % 24;
                int m = TimeManager.CurrentMinute;
                CommandsTime.Time(h.ToString("00") + ":" + m.ToString("00"));
                SetStatus("时间已调整 " + (hours > 0 ? "+" : "") + hours + " 小时（当天时刻回绕）。");
            }
            catch (Exception ex)
            {
                SetStatus("调整时间失败: " + ex.Message, true);
            }
        }

        private static string FormatSpeed(float value)
        {
            if (value < 0.001f) return "0x（暂停）";
            return value.ToString("0.##", CultureInfo.InvariantCulture) + "x";
        }

        // -------------------------------------------------------------------
        // Tab: operations / production accelerator
        // -------------------------------------------------------------------

        private void DrawOpsTab(Rect a)
        {
            float x = a.x;
            float y = a.y;
            float w = a.width;
            float gap = 8f;

            GUI.Label(new Rect(x, y, 420f, 30f), "生产加速器（Mod 新设备）", _sectionStyle);
            GUI.Label(new Rect(x, y + 34f, w, 26f),
                "一个由 Mod 提供的新装置：开启后为所有地块的员工加载生产加速效果。", _bodyStyle);

            string prodState = _productionBoost > 1.0001f
                ? "运行中: ×" + _productionBoost.ToString("0", CultureInfo.InvariantCulture)
                : "当前: 关闭（1x）";
            GUI.Label(new Rect(x, y + 64f, w, 30f), prodState, _countStyle);

            string[] prodLabels = { "关闭 1x", "2x", "5x", "10x" };
            float[] prodValues = { 1f, 2f, 5f, 10f };
            float pbw = (w - gap * (prodLabels.Length - 1)) / prodLabels.Length;
            for (int i = 0; i < prodLabels.Length; i++)
            {
                bool active = Mathf.Abs(_productionBoost - prodValues[i]) < 0.001f;
                if (GUI.Button(new Rect(x + i * (pbw + gap), y + 102f, pbw, 40f), prodLabels[i], active ? _selectedButtonStyle : _buttonStyle))
                {
                    SetProductionBoost(prodValues[i]);
                }
            }

            GUI.Label(new Rect(x, y + 148f, w, 24f),
                "只加速员工在设备上加工/培育产品时的进化速度，不改变昼夜、工资或建造速度。开启时以所选倍率为准。", _noteStyle);

            DrawDivider(x, y + 186f, w);

            float oy = y + 200f;
            GUI.Label(new Rect(x, oy, w, 30f), "批量经营 · 一键维护", _sectionStyle);
            GUI.Label(new Rect(x, oy + 34f, w, 24f),
                "对全部已购地块的所有设备和员工生效：", _noteStyle);

            float bw = (w - 2f * gap) / 3f;
            if (GUI.Button(new Rect(x, oy + 70f, bw, 44f), "修复全部设备", _buttonStyle))
            {
                RepairAllAppliances();
            }
            if (GUI.Button(new Rect(x + bw + gap, oy + 70f, bw, 44f), "补满员工需求", _buttonStyle))
            {
                RefillAllEmployeeNeeds();
            }
            if (GUI.Button(new Rect(x + 2f * (bw + gap), oy + 70f, bw, 44f), "设备接受全部品质", _buttonStyle))
            {
                AcceptAllProductQualities();
            }

            GUI.Label(new Rect(x, oy + 132f, w, 70f),
                "· 修复全部设备：重置每台设备的损坏状态与耐久，并扑灭当前火情。\n" +
                "· 补满员工需求：把每名员工的生理需求恢复到最大值。\n" +
                "· 设备接受全部品质：让所有设备的质量筛选接受全部品质的商品。\n" +
                "本版批量经营只包含以上维护操作；一键补货、收获和地面清理还需要更深入适配库存与任务系统。", _noteStyle);
        }

        private void SetProductionBoost(float value)
        {
            try
            {
                float old = _productionBoost;
                _productionBoost = value;
                if (value <= 1.0001f)
                {
                    ApplyProductionBoost(1f);
                }
                else
                {
                    ApplyProductionBoost(value);
                }
                SetStatus(value > 1.0001f
                    ? "生产加速器已开启：×" + value.ToString("0", CultureInfo.InvariantCulture) + "。"
                    : "生产加速器已关闭。");
#if TOOLBOX_TEST
                LogProductionBoostForTesting(value);
#endif
            }
            catch (Exception ex)
            {
                _productionBoost = 1f;
                SetStatus("切换生产加速器失败: " + ex.Message, true);
            }
        }

        // -------------------------------------------------------------------
        // Tab: staff
        // -------------------------------------------------------------------

        private void DrawStaffTab(Rect a)
        {
            float x = a.x;
            float y = a.y;
            float w = a.width;

            if (_hasPlot)
            {
                GUI.Label(new Rect(x, y, w, 30f), "当前地块 #" + _plotNumber, _sectionStyle);
                GUI.Label(new Rect(x + w - 440f, y + 2f, 440f, 28f),
                    "员工 " + _employeeTotal + " / " + _maxEmployees + "    其中佣兵 " + _mercenaryCount + " 名", _bodyRightStyle);
            }
            else
            {
                GUI.Label(new Rect(x, y, w, 30f), "未找到可用的已购地块", _sectionStyle);
                GUI.Label(new Rect(x + w - 440f, y + 2f, 440f, 28f), "请先购买并进入一块地产", _bodyRightStyle);
            }

            float colType = x;
            float colCount = x + 112f;
            float colCost = x + 188f;
            float colSingle = x + 330f;
            float colFill = x + 470f;
            float colFire = x + 636f;
            float rowY = y + 42f;
            GUI.Label(new Rect(colType, rowY, 110f, 24f), "职业", _noteSmallStyle);
            GUI.Label(new Rect(colCount, rowY, 80f, 24f), "人数", _noteSmallStyle);
            GUI.Label(new Rect(colCost, rowY, 130f, 24f), "雇佣价", _noteSmallStyle);
            GUI.Label(new Rect(colSingle, rowY, 130f, 24f), "批量雇佣", _noteSmallStyle);
            GUI.Label(new Rect(colFire, rowY, 200f, 24f), "批量解雇", _noteSmallStyle);

            float rowTop = y + 72f;
            const float rowHeight = 48f;
            const float rowGap = 6f;
            for (int i = 0; i < StaffTypes.Length; i++)
            {
                EmployeeType type = StaffTypes[i];
                int idx = (int)type;
                int cost = _hireCosts[idx];
                int count = _typeCounts[idx];
                int fireable = _fireableCounts[idx];
                float ry = rowTop + i * (rowHeight + rowGap);

                GUI.DrawTexture(new Rect(x, ry, w, rowHeight), _rowTexture);
                GUI.Label(new Rect(colType, ry, 112f, rowHeight), StaffNames[i], _bodyStyle);
                GUI.Label(new Rect(colCount, ry, 80f, rowHeight), count.ToString(), _bodyStyle);
                GUI.Label(new Rect(colCost, ry, 140f, rowHeight), FormatMoney(cost), _bodyStyle);

                bool hasRoom = _hasPlot && _employeeTotal < _maxEmployees;
                bool canAfford = cost >= 0 && _balanceCents >= cost;
                GUI.enabled = hasRoom && canAfford;
                if (GUI.Button(new Rect(colSingle, ry + 6f, 118f, 36f), "雇 1 名", _smallButtonStyle))
                {
                    HireEmployees(type, 1);
                }
                GUI.enabled = hasRoom && canAfford;
                if (GUI.Button(new Rect(colFill, ry + 6f, 144f, 36f), "雇满", _smallButtonStyle))
                {
                    HireEmployees(type, -1);
                }
                GUI.enabled = _hasPlot && fireable > 0;
                if (GUI.Button(new Rect(colFire, ry + 6f, 156f, 36f), "解雇全部 (" + fireable + ")", _dangerStyle))
                {
                    FireEmployees(type);
                }
                GUI.enabled = true;
            }

            float noteY = rowTop + 4f * (rowHeight + rowGap) + 4f;
            GUI.Label(new Rect(x, noteY, w, 24f),
                "雇佣使用原生价格与当前地块容量；守卫的解雇会跳过“佣兵”前缀。未选中地块时使用第一块已购地块。",
                _noteSmallStyle);

            float ay = y + 324f;
            GUI.Label(new Rect(x, ay, w, 28f), "智能排班（按需轮休）", _sectionStyle);
            string smartState = _smartScheduleEnabled
                ? "开启 · 值班 " + _smartWorkingCount + " · 休息 " + _smartRestingCount +
                  " · 全员最低需求 " + _smartLowestNeed.ToString("0.0") + " / 100"
                : "关闭";
            GUI.Label(new Rect(x, ay + 27f, w, 26f), "状态：" + smartState, _bodyStyle);
            GUI.Label(new Rect(x, ay + 55f, w, 58f),
                "每 0.2 秒读取每名员工的饥饿、膀胱、娱乐、卫生、精力。任一需求 ≤60 或平均 ≤65 就安排休息（暂停工作）；同一地块最多 1/3 员工同时休息（最低需求 ≤30 时优先紧急休息）。\n" +
                "休息满 60 游戏分钟后唤醒并恢复全部需求，再回到工作日程。关闭时恢复原日程；带存档读档后检测到已启用会自动接续。",
                _noteStyle);

            GUI.enabled = _hasPlot;
            if (GUI.Button(new Rect(x, ay + 118f, 480f, 42f),
                    _smartScheduleEnabled ? "关闭智能排班（恢复原日程）" : "开启智能排班（按需求轮休）",
                    _smartScheduleEnabled ? _selectedButtonStyle : _buttonStyle))
            {
                ToggleSmartSchedule();
            }
            GUI.enabled = true;

            GUI.Label(new Rect(x, ay + 164f, w, 22f),
                "新员工会自动加入；启用期间请勿在游戏里手动改这些员工的日程。", _noteSmallStyle);
        }

        // -------------------------------------------------------------------
        // Tab: attacks
        // -------------------------------------------------------------------

        private void DrawAttackTab(Rect a)
        {
            float x = a.x;
            float y = a.y;
            float w = a.width;

            GUI.Label(new Rect(x, y, w, 30f), "袭击管理", _sectionStyle);

            string headline;
            if (_attackGroups > 0)
            {
                headline = "袭击进行中： " + _attackGroups + " 组  ·  敌人存活 " + _attackAlive + " / " + _attackTotal;
            }
            else
            {
                headline = "当前没有活跃袭击";
            }
            GUI.Label(new Rect(x, y + 44f, w, 34f), headline, _countStyle);

            GUI.DrawTexture(new Rect(x, y + 94f, w, 110f), _rowTexture);
            GUI.Label(new Rect(x + 20f, y + 104f, 400f, 28f), "活跃袭击组: " + _attackGroups, _bodyStyle);
            GUI.Label(new Rect(x + 20f, y + 134f, 400f, 28f), "敌人存活 / 总数: " + _attackAlive + " / " + _attackTotal, _bodyStyle);
            GUI.Label(new Rect(x + 20f, y + 164f, 520f, 28f), "自动击退新袭击: " + (_autoRepel ? "开启（自动清场）" : "关闭"), _bodyStyle);

            GUI.enabled = _attackAlive > 0;
            if (GUI.Button(new Rect(x, y + 232f, 310f, 44f), "立即击退当前袭击", _buttonStyle))
            {
                int killed = KillAllAttackers();
                RefreshAttackState();
                if (killed > 0) SetStatus("已击退 " + killed + " 名入侵者，当前袭击将结束。");
                else SetStatus("没有可击退的存活入侵者。");
            }
            GUI.enabled = true;

            if (GUI.Button(new Rect(x + 330f, y + 232f, 310f, 44f),
                    _autoRepel ? "关闭自动击退" : "开启自动击退", _autoRepel ? _selectedButtonStyle : _buttonStyle))
            {
                _autoRepel = !_autoRepel;
                if (_autoRepel)
                {
                    int killed = KillAllAttackers();
                    RefreshAttackState();
                    SetStatus(killed > 0
                        ? "自动击退已开启，并立即击退了 " + killed + " 名入侵者。"
                        : "自动击退已开启；以后出现的入侵者会被立即击杀。");
                }
                else
                {
                    SetStatus("自动击退已关闭，游戏会恢复正常袭击。");
                }
            }

            GUI.Label(new Rect(x, y + 294f, w, 90f),
                "· 立即击退：调用游戏自身的死亡处理，击杀当前所有存活的入侵者，让袭击正常结算结束。\n" +
                "· 自动击退：在本局游戏中持续检查，一旦发现新的入侵者就立即击杀。它不修改剧情或游戏原本的袭击时间表。\n" +
                "· 该开关只保存在内存中，退出游戏后默认关闭。", _noteStyle);

            GUI.Label(new Rect(x, y + 408f, w, 24f),
                "建议先点击「立即击退」测试；自动击退在面板打开或关闭时都会持续工作。", _noteSmallStyle);
        }
    }
}
