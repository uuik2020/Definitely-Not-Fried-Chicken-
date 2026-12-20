using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Il2Cpp;
using Il2CppStartUp;
using MelonLoader;
using UnityEngine;
using UnityEngine.SceneManagement;

[assembly: MelonInfo(typeof(DopeloopSaveMod.DopeloopSaveMod), "DopeLoop Save Points", "1.0.0", "DopeLoop Save Mod")]
[assembly: MelonGame("Dope Games", "DNFC")]

namespace DopeloopSaveMod
{
    public sealed class SaveSlot
    {
        public string SaveName;
        public DateTime Timestamp;
        public string FilePath;
        public string FileName;
        public long SizeBytes;
    }

    public sealed class DopeloopSaveMod : MelonMod
    {
        private const int PageSize = 7;
        private const float RowHeight = 46f;
        private const float RowGap = 6f;

        private readonly List<SaveSlot> _slots = new List<SaveSlot>();

        private string _sceneName = "";
        private bool _panelOpen;
        private bool _confirmMenu;
        private bool _busy;
        private SaveSlot _selected;
        private int _page;
        private string _toast = "";
        private float _toastUntil;
        private bool _toastIsError;
        private string _lastToast = "";

        private bool _stylesReady;
        private Texture2D _panelTexture;
        private Texture2D _rowTexture;
        private Texture2D _rowSelectedTexture;
        private Texture2D _buttonTexture;
        private Texture2D _buttonHoverTexture;
        private Texture2D _buttonActiveTexture;
        private Texture2D _accentTexture;
        private GUIStyle _panelStyle;
        private GUIStyle _titleStyle;
        private GUIStyle _subtitleStyle;
        private GUIStyle _rowStyle;
        private GUIStyle _rowSelectedStyle;
        private GUIStyle _buttonStyle;
        private GUIStyle _smallButtonStyle;
        private GUIStyle _noteStyle;
        private GUIStyle _toastStyle;

        private float _toolbarX = 16f;
        private float _toolbarY = 16f;
        private bool _toolbarPositioned;
        private bool _draggingToolbar;
        private Vector2 _dragOffset;

        private bool _autoLoadPending;
        private bool _autoLoadTimerArmed;
        private bool _autoLoadStarted;
        private float _autoLoadNotBefore;
        private string _autoLoadSaveName;
        private string _autoLoadFileName;
        private DateTime _autoLoadTimestamp;

        public override void OnInitializeMelon()
        {
            MelonLogger.Msg("DopeLoop Save Points loaded. F8 toggles the save-point panel.");
            ReadPendingAutoLoad();
        }

        public override void OnUpdate()
        {
            if (!_autoLoadPending || _autoLoadStarted) return;
            try
            {
                string scene = SceneManager.GetActiveScene().name;
                if (scene != "MainMenu") return;

                if (!_autoLoadTimerArmed)
                {
                    _autoLoadTimerArmed = true;
                    _autoLoadNotBefore = Time.realtimeSinceStartup + 2f;
                    return;
                }
                if (Time.realtimeSinceStartup < _autoLoadNotBefore) return;

                _autoLoadStarted = true;
                _autoLoadPending = false;
                BeginPendingAutoLoad();
            }
            catch (Exception ex)
            {
                MelonLogger.Error("Automatic save load failed: " + ex);
                _autoLoadPending = false;
            }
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
                _confirmMenu = false;
                _selected = null;
                _draggingToolbar = false;
            }
        }

        public override void OnGUI()
        {
            // The panel is only for gameplay. The main menu already has its own save browser.
            string scene = _sceneName;
            try
            {
                string activeScene = SceneManager.GetActiveScene().name;
                if (!string.IsNullOrEmpty(activeScene)) scene = activeScene;
            }
            catch
            {
            }
            if (scene != "CityGameplay") return;

            // Never let the panel act while the game is still bringing the city up.
            try
            {
                GameSaveHandler handler = GameSaveHandler.Instance;
                if (handler != null && (handler.IsLoading || handler.IsInitialising || handler.IsPostInitialising))
                    return;
            }
            catch
            {
            }

            EnsureStyles();

            Event ev = Event.current;
            if (ev != null && ev.type == EventType.KeyDown)
            {
                if (ev.keyCode == KeyCode.F8)
                {
                    _panelOpen = !_panelOpen;
                    _confirmMenu = false;
                    if (_panelOpen) RefreshSlots();
                    ev.Use();
                }
                else if (ev.keyCode == KeyCode.Escape && (_panelOpen || _confirmMenu))
                {
                    _panelOpen = false;
                    _confirmMenu = false;
                    _selected = null;
                    ev.Use();
                }
            }

            float scale = Mathf.Max(0.5f, Screen.height / 1080f);
            float virtualWidth = Screen.width / scale;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            GUI.depth = 0;

            if (!_toolbarPositioned)
            {
                _toolbarPositioned = true;
                _toolbarX = Mathf.Max(12f, (virtualWidth - 326f) * 0.5f);
                _toolbarY = 6f;
            }

            if (_panelOpen || _confirmMenu)
            {
                Color old = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, 0.58f);
                GUI.DrawTexture(new Rect(0f, 0f, virtualWidth, 1080f), Texture2D.whiteTexture);
                GUI.color = old;
            }

            DrawToolbar(virtualWidth);

            if (_confirmMenu)
            {
                DrawConfirmReturnToMenu(virtualWidth);
            }
            else if (_panelOpen)
            {
                DrawSavePanel(virtualWidth);
            }

            DrawToast(virtualWidth);
        }

        private void DrawToolbar(float virtualWidth)
        {
            HandleToolbarDrag();

            Rect bar = new Rect(_toolbarX, _toolbarY, 326f, 50f);
            GUI.DrawTexture(bar, _panelTexture);
            GUI.DrawTexture(new Rect(bar.x, bar.y, 3f, bar.height), _accentTexture);

            if (GUI.Button(new Rect(bar.x + 10f, bar.y + 7f, 142f, 36f), "存档时间点", _buttonStyle))
            {
                _panelOpen = !_panelOpen;
                _confirmMenu = false;
                _selected = null;
                if (_panelOpen) RefreshSlots();
            }

            if (GUI.Button(new Rect(bar.x + 160f, bar.y + 7f, 154f, 36f), "返回主菜单", _buttonStyle))
            {
                _confirmMenu = true;
                _panelOpen = false;
                _selected = null;
            }
        }

        private void HandleToolbarDrag()
        {
            Event ev = Event.current;
            if (ev == null) return;

            // A small grip on the far left of the bar lets the player move it away from HUD elements.
            Rect grip = new Rect(_toolbarX - 10f, _toolbarY, 14f, 50f);
            if (ev.type == EventType.MouseDown && ev.button == 0 && grip.Contains(ev.mousePosition))
            {
                _draggingToolbar = true;
                _dragOffset = ev.mousePosition - new Vector2(_toolbarX, _toolbarY);
                ev.Use();
            }
            else if (_draggingToolbar)
            {
                Vector2 mouse = ev.mousePosition;
                _toolbarX = mouse.x - _dragOffset.x;
                _toolbarY = mouse.y - _dragOffset.y;
                _toolbarX = Mathf.Clamp(_toolbarX, 12f, Mathf.Max(12f, Screen.width / Mathf.Max(0.5f, Screen.height / 1080f) - 350f));
                _toolbarY = Mathf.Clamp(_toolbarY, 8f, 1020f);
                if (ev.type == EventType.MouseUp)
                {
                    _draggingToolbar = false;
                }
                ev.Use();
            }
        }

        private void DrawSavePanel(float virtualWidth)
        {
            const float panelWidth = 680f;
            float listTop = 96f;
            float listHeight = PageSize * (RowHeight + RowGap);
            float paginationY = listTop + listHeight + 2f;
            float infoY = paginationY + 46f;
            float actionY = infoY + 30f;
            float noteY = actionY + 48f;
            float panelHeight = noteY + 40f;
            float x = (virtualWidth - panelWidth) * 0.5f;
            float y = Mathf.Max(40f, (1080f - panelHeight) * 0.5f);

            Rect panel = new Rect(x, y, panelWidth, panelHeight);
            GUI.DrawTexture(panel, _panelTexture);
            GUI.DrawTexture(new Rect(x, y, panelWidth, 3f), _accentTexture);

            GUI.Label(new Rect(x + 22f, y + 16f, 420f, 34f), "存档时间点", _titleStyle);
            GUI.Label(new Rect(x + 22f, y + 54f, 380f, 26f), "当前存档: " + CurrentSaveName(), _subtitleStyle);

            if (GUI.Button(new Rect(x + panelWidth - 58f, y + 16f, 34f, 34f), "×", _smallButtonStyle))
            {
                _panelOpen = false;
                _selected = null;
                return;
            }

            if (GUI.Button(new Rect(x + panelWidth - 234f, y + 52f, 102f, 30f), "保存当前进度", _smallButtonStyle))
            {
                SaveCurrentProgress();
            }

            if (GUI.Button(new Rect(x + panelWidth - 124f, y + 52f, 102f, 30f), "刷新", _smallButtonStyle))
            {
                RefreshSlots();
                ShowToast("存档列表已刷新", false);
            }

            int pageCount = Mathf.Max(1, Mathf.CeilToInt(_slots.Count / (float)PageSize));
            _page = Mathf.Clamp(_page, 0, pageCount - 1);

            if (_slots.Count == 0)
            {
                GUI.Label(new Rect(x + 24f, y + listTop + 16f, panelWidth - 48f, 30f),
                    "没有找到可用的存档时间点。", _subtitleStyle);
            }
            else
            {
                int start = _page * PageSize;
                for (int i = 0; i < PageSize; i++)
                {
                    int index = start + i;
                    if (index >= _slots.Count) break;

                    SaveSlot slot = _slots[index];
                    bool selected = _selected != null && _selected.FilePath == slot.FilePath;
                    Rect row = new Rect(x + 20f, y + listTop + i * (RowHeight + RowGap), panelWidth - 40f, RowHeight);
                    string label = BuildSlotLabel(slot);
                    if (GUI.Button(row, label, selected ? _rowSelectedStyle : _rowStyle))
                    {
                        _selected = slot;
                    }
                }
            }

            // Pagination
            GUI.Label(new Rect(x + 22f, y + paginationY + 4f, 180f, 28f),
                "第 " + (_page + 1) + " / " + pageCount + " 页", _subtitleStyle);

            bool hasPrev = _page > 0;
            bool hasNext = _page < pageCount - 1;
            GUI.enabled = hasPrev && !_busy;
            if (GUI.Button(new Rect(x + panelWidth - 196f, y + paginationY, 82f, 30f), "上一页", _smallButtonStyle))
            {
                _page--;
            }
            GUI.enabled = hasNext && !_busy;
            if (GUI.Button(new Rect(x + panelWidth - 106f, y + paginationY, 82f, 30f), "下一页", _smallButtonStyle))
            {
                _page++;
            }
            GUI.enabled = !_busy;

            string selectedText = _selected == null
                ? "请选择一个时间点，然后点击“加载所选存档”。"
                : "已选: " + _selected.SaveName + "  ·  " + _selected.Timestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            GUI.Label(new Rect(x + 22f, y + infoY, panelWidth - 44f, 26f), selectedText, _subtitleStyle);

            GUI.enabled = _selected != null && !_busy;
            if (GUI.Button(new Rect(x + 22f, y + actionY, 184f, 38f), "加载所选存档", _buttonStyle))
            {
                BeginLoadSelected();
            }
            GUI.enabled = !_busy;
            if (GUI.Button(new Rect(x + 216f, y + actionY, 92f, 38f), "取消", _buttonStyle))
            {
                _panelOpen = false;
                _selected = null;
            }
            if (GUI.Button(new Rect(x + panelWidth - 166f, y + actionY, 144f, 38f), "返回主菜单", _buttonStyle))
            {
                _confirmMenu = true;
                _panelOpen = false;
                _selected = null;
            }
            GUI.enabled = true;

            GUI.Label(new Rect(x + 22f, y + noteY, panelWidth - 44f, 34f),
                "加载前会先保存当前进度，然后游戏自动重启并载入所选时间点。每个存档最多保留 10 个自动备份。", _noteStyle);
        }

        private void DrawConfirmReturnToMenu(float virtualWidth)
        {
            const float width = 540f;
            const float height = 232f;
            float x = (virtualWidth - width) * 0.5f;
            float y = (1080f - height) * 0.5f;

            GUI.DrawTexture(new Rect(x, y, width, height), _panelTexture);
            GUI.DrawTexture(new Rect(x, y, width, 3f), _accentTexture);

            GUI.Label(new Rect(x + 28f, y + 22f, width - 56f, 34f), "返回主菜单", _titleStyle);
            GUI.Label(new Rect(x + 28f, y + 70f, width - 56f, 62f),
                "将先保存当前进度，然后游戏自动重启并回到主菜单。\n当前界面状态会被关闭，已保存的存档不受影响。", _noteStyle);

            if (GUI.Button(new Rect(x + 28f, y + height - 64f, 162f, 40f), "确认返回", _buttonStyle))
            {
                ReturnToMainMenu();
            }
            if (GUI.Button(new Rect(x + 206f, y + height - 64f, 110f, 40f), "取消", _buttonStyle))
            {
                _confirmMenu = false;
            }
        }

        private void DrawToast(float virtualWidth)
        {
            if (string.IsNullOrEmpty(_toast) || Time.realtimeSinceStartup > _toastUntil) return;
            float width = Mathf.Min(760f, virtualWidth - 40f);
            float x = (virtualWidth - width) * 0.5f;
            float y = 1002f;
            Color old = GUI.color;
            GUI.color = _toastIsError ? new Color(0.48f, 0.12f, 0.12f, 1f) : new Color(0.08f, 0.27f, 0.16f, 1f);
            GUI.DrawTexture(new Rect(x, y, width, 42f), Texture2D.whiteTexture);
            GUI.color = old;
            GUI.DrawTexture(new Rect(x, y, 4f, 42f), _accentTexture);
            GUI.Label(new Rect(x + 16f, y + 5f, width - 24f, 32f), _toast, _toastStyle);
        }

        private void RefreshSlots()
        {
            _slots.Clear();
            try
            {
                string dir = SaveDirectory();
                if (!Directory.Exists(dir)) return;

                FileInfo[] files = new DirectoryInfo(dir).GetFiles("*.bytes");
                foreach (FileInfo file in files)
                {
                    if (string.Equals(file.Name, "InProgressSave.bytes", StringComparison.OrdinalIgnoreCase))
                        continue;

                    SaveSlot slot = TryParseSlot(file);
                    if (slot != null) _slots.Add(slot);
                }

                _slots.Sort((a, b) =>
                {
                    int cmp = b.Timestamp.CompareTo(a.Timestamp);
                    if (cmp != 0) return cmp;
                    return string.Compare(a.SaveName, b.SaveName, StringComparison.Ordinal);
                });

                if (_selected != null)
                {
                    SaveSlot stillThere = _slots.Find(s => s.FilePath == _selected.FilePath);
                    _selected = stillThere;
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Error("Failed to list save files: " + ex);
                ShowToast("读取存档列表失败，详见日志", true);
            }
        }

        private static SaveSlot TryParseSlot(FileInfo file)
        {
            try
            {
                string encoded = Path.GetFileNameWithoutExtension(file.Name);
                string decoded = Encoding.UTF8.GetString(Convert.FromBase64String(encoded));

                // The timestamp itself contains an underscore: "<name>_ddMMyyyy_HHmmss".
                int timeSeparator = decoded.LastIndexOf('_');
                if (timeSeparator <= 0) return null;

                int nameSeparator = decoded.LastIndexOf('_', timeSeparator - 1);
                if (nameSeparator <= 0) return null;

                string timestamp = decoded.Substring(nameSeparator + 1);
                if (timestamp.Length != 15 || timestamp[8] != '_') return null;

                DateTime when;
                if (!DateTime.TryParseExact(timestamp, "ddMMyyyy_HHmmss", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out when))
                    return null;

                string name = decoded.Substring(0, nameSeparator);
                if (string.IsNullOrEmpty(name)) return null;

                return new SaveSlot
                {
                    SaveName = name,
                    Timestamp = when,
                    FilePath = file.FullName,
                    FileName = file.Name,
                    SizeBytes = file.Length
                };
            }
            catch
            {
                return null;
            }
        }

        private static string SaveDirectory()
        {
            return Path.Combine(Application.streamingAssetsPath, "FacilityData");
        }

        private static string BuildSlotLabel(SaveSlot slot)
        {
            string name = slot.SaveName;
            if (name.Length > 24) name = name.Substring(0, 21) + "...";
            string size = (slot.SizeBytes / 1048576f).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
            return name + "      " + slot.Timestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "      " + size;
        }

        private string CurrentSaveName()
        {
            try
            {
                string name = SaveSelected.SaveGameNameSelected;
                return string.IsNullOrEmpty(name) ? "(未选择)" : name;
            }
            catch
            {
                return "(未知)";
            }
        }

        private void SaveCurrentProgress()
        {
            if (_busy) return;
            _busy = true;
            try
            {
                GameSaveHandler handler = GameSaveHandler.Instance;
                if (handler == null) throw new InvalidOperationException("GameSaveHandler.Instance is null");
                string name = SaveSelected.SaveGameNameSelected;
                if (string.IsNullOrEmpty(name)) throw new InvalidOperationException("No active save is selected");

                handler.OverwriteSaveGame(false);
                RefreshSlots();
                ShowToast("当前进度已保存", false);
                MelonLogger.Msg("Manual save point created for '" + name + "'");
            }
            catch (Exception ex)
            {
                MelonLogger.Error("Failed to save current progress: " + ex);
                ShowToast("保存当前进度失败，详见日志", true);
            }
            finally
            {
                _busy = false;
            }
        }

        private void BeginLoadSelected()
        {
            if (_busy || _selected == null) return;
            SaveSlot target = _selected;
            _busy = true;

            try
            {
                if (!File.Exists(target.FilePath))
                    throw new FileNotFoundException("The selected save file no longer exists", target.FilePath);

                byte[] targetBytes = File.ReadAllBytes(target.FilePath);
                GameSaveHandler handler = GameSaveHandler.Instance;
                if (handler == null) throw new InvalidOperationException("GameSaveHandler.Instance is null");
                string currentName = SaveSelected.SaveGameNameSelected;

                if (!string.IsNullOrEmpty(currentName))
                {
                    bool saveSucceeded = false;
                    try
                    {
                        handler.OverwriteSaveGame(false);
                        saveSucceeded = true;
                    }
                    finally
                    {
                        // OverwriteSaveGame prunes old automatic backups. If the selected historical
                        // file happened to be the oldest one, put it back before relaunching.
                        if (!File.Exists(target.FilePath))
                        {
                            File.WriteAllBytes(target.FilePath, targetBytes);
                            MelonLogger.Msg("Restored the selected save point after backup pruning.");
                        }
                    }
                    if (!saveSucceeded)
                        throw new InvalidOperationException("Saving current progress did not complete");
                }

                // A clean process is required here: the game initializes several static
                // coordinators during scene start and is not designed to reload a save inside a
                // live session. Save the request, quit, and let the helper relaunch us.
                WritePendingLoad(target);
                try
                {
                    StartRelaunchHelper();
                }
                catch
                {
                    DeletePendingLoad();
                    throw;
                }

                MelonLogger.Msg("Prepared save point '" + target.SaveName + "' @ " +
                                target.Timestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) +
                                "; restarting the game to load it.");
                _panelOpen = false;
                _selected = null;
                _confirmMenu = false;
                Application.Quit();
            }
            catch (Exception ex)
            {
                MelonLogger.Error("Failed to load save point: " + ex);
                ShowToast("加载存档失败，已留在当前游戏。详见日志", true);
                _busy = false;
            }
        }

        private void ReturnToMainMenu()
        {
            if (_busy) return;
            _busy = true;
            try
            {
                GameSaveHandler handler = GameSaveHandler.Instance;
                if (handler == null) throw new InvalidOperationException("GameSaveHandler.Instance is null");
                string currentName = SaveSelected.SaveGameNameSelected;
                if (!string.IsNullOrEmpty(currentName))
                {
                    handler.OverwriteSaveGame(false);
                }

                DeletePendingLoad();
                StartRelaunchHelper();
                MelonLogger.Msg("Saved current progress; restarting the game to return to the main menu.");

                _panelOpen = false;
                _confirmMenu = false;
                _selected = null;
                Application.Quit();
            }
            catch (Exception ex)
            {
                MelonLogger.Error("Failed to return to the main menu: " + ex);
                ShowToast("返回主菜单失败，已留在当前游戏。详见日志", true);
                _busy = false;
            }
        }

        private static string ModDataDirectory()
        {
            return Path.Combine(Application.persistentDataPath, "DopeloopSaveMod");
        }

        private static string PendingLoadPath()
        {
            return Path.Combine(ModDataDirectory(), "pending_load.txt");
        }

        private static string Encode(string value)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(value ?? ""));
        }

        private static string Decode(string value)
        {
            return Encoding.UTF8.GetString(Convert.FromBase64String(value));
        }

        private void WritePendingLoad(SaveSlot target)
        {
            Directory.CreateDirectory(ModDataDirectory());
            string content = string.Join("\n", new[]
            {
                "load",
                Encode(target.SaveName),
                Encode(target.Timestamp.ToString("o", CultureInfo.InvariantCulture)),
                Encode(target.FileName)
            });
            File.WriteAllText(PendingLoadPath(), content, new UTF8Encoding(false));
        }

        private void DeletePendingLoad()
        {
            try
            {
                if (File.Exists(PendingLoadPath())) File.Delete(PendingLoadPath());
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("Could not remove pending load file: " + ex.Message);
            }
        }

        private void ReadPendingAutoLoad()
        {
            try
            {
                string path = PendingLoadPath();
                if (!File.Exists(path)) return;

                string[] lines = File.ReadAllLines(path);
                if (lines.Length >= 4 && lines[0] == "load")
                {
                    _autoLoadSaveName = Decode(lines[1]);
                    _autoLoadTimestamp = DateTime.ParseExact(Decode(lines[2]), "o", CultureInfo.InvariantCulture,
                        DateTimeStyles.RoundtripKind);
                    _autoLoadFileName = Decode(lines[3]);
                    _autoLoadPending = !string.IsNullOrEmpty(_autoLoadSaveName);
                    if (_autoLoadPending)
                    {
                        MelonLogger.Msg("A save point was requested before the restart: " + _autoLoadSaveName);
                    }
                }
                File.Delete(path);
            }
            catch (Exception ex)
            {
                MelonLogger.Error("Could not read pending save load: " + ex);
                DeletePendingLoad();
            }
        }

        private void BeginPendingAutoLoad()
        {
            try
            {
                var il2CppDate = new Il2CppSystem.DateTime(
                    _autoLoadTimestamp.Year, _autoLoadTimestamp.Month, _autoLoadTimestamp.Day,
                    _autoLoadTimestamp.Hour, _autoLoadTimestamp.Minute, _autoLoadTimestamp.Second);
                var nullableDate = new Il2CppSystem.Nullable<Il2CppSystem.DateTime>(il2CppDate);

                SaveSelected.SaveGameNameSelected = _autoLoadSaveName;
                SaveSelected.saveDateTimeSelected = nullableDate;
                SaveSelected.fileNameSelected = _autoLoadFileName;

                MelonLogger.Msg("Loading requested save point: " + _autoLoadSaveName + " @ " +
                                _autoLoadTimestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                SceneManager.LoadScene("Loading");
            }
            catch (Exception ex)
            {
                MelonLogger.Error("Failed to start loading the requested save point: " + ex);
            }
        }

        private void StartRelaunchHelper()
        {
            string gameRoot = Path.GetDirectoryName(Application.dataPath);
            if (string.IsNullOrEmpty(gameRoot)) throw new InvalidOperationException("Could not locate the game folder");
            string gameExe = Path.Combine(gameRoot, "DNFC.exe");
            if (!File.Exists(gameExe)) throw new FileNotFoundException("Could not find DNFC.exe", gameExe);

            Directory.CreateDirectory(ModDataDirectory());
            string scriptPath = Path.Combine(ModDataDirectory(), "relaunch.ps1");
            int processId = Process.GetCurrentProcess().Id;

            string script =
                "$ErrorActionPreference = 'SilentlyContinue'\r\n" +
                "$p = Get-Process -Id " + processId + "\r\n" +
                "if ($p) { $p.WaitForExit(60000) | Out-Null }\r\n" +
                "Start-Sleep -Milliseconds 900\r\n" +
                "Start-Process -FilePath " + PsQuote(gameExe) + " -WorkingDirectory " + PsQuote(gameRoot) + "\r\n";
            File.WriteAllText(scriptPath, script, new UTF8Encoding(false));

            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File \"" + scriptPath + "\"",
                WorkingDirectory = gameRoot,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            Process helper = Process.Start(startInfo);
            if (helper == null) throw new InvalidOperationException("Could not start the relaunch helper");
        }

        private static string PsQuote(string value)
        {
            return "'" + value.Replace("'", "''") + "'";
        }

        private void ShowToast(string message, bool isError)
        {
            _toast = message;
            _toastUntil = Time.realtimeSinceStartup + 5f;
            _toastIsError = isError;
            if (_lastToast != message)
            {
                _lastToast = message;
                if (isError) MelonLogger.Warning(message);
            }
        }

        private void EnsureStyles()
        {
            if (_stylesReady) return;
            _stylesReady = true;

            _panelTexture = MakeTexture(new Color(0.055f, 0.063f, 0.086f, 0.98f));
            _rowTexture = MakeTexture(new Color(0.12f, 0.135f, 0.175f, 1f));
            _rowSelectedTexture = MakeTexture(new Color(0.34f, 0.24f, 0.09f, 1f));
            _buttonTexture = MakeTexture(new Color(0.16f, 0.18f, 0.235f, 1f));
            _buttonHoverTexture = MakeTexture(new Color(0.23f, 0.26f, 0.34f, 1f));
            _buttonActiveTexture = MakeTexture(new Color(0.75f, 0.51f, 0.19f, 1f));
            _accentTexture = MakeTexture(new Color(1f, 0.69f, 0.25f, 1f));

            _panelStyle = new GUIStyle();
            _panelStyle.normal.background = _panelTexture;

            _titleStyle = NewTextStyle(24, FontStyle.Bold, TextAnchor.MiddleLeft);
            _titleStyle.normal.textColor = new Color(1f, 0.95f, 0.85f, 1f);

            _subtitleStyle = NewTextStyle(16, FontStyle.Normal, TextAnchor.MiddleLeft);
            _subtitleStyle.normal.textColor = new Color(0.82f, 0.86f, 0.92f, 1f);

            _noteStyle = NewTextStyle(14, FontStyle.Normal, TextAnchor.UpperLeft);
            _noteStyle.normal.textColor = new Color(0.64f, 0.69f, 0.77f, 1f);
            _noteStyle.wordWrap = true;

            _rowStyle = NewTextStyle(16, FontStyle.Normal, TextAnchor.MiddleLeft);
            _rowStyle.normal.background = _rowTexture;
            _rowStyle.hover.background = _buttonHoverTexture;
            _rowStyle.active.background = _buttonActiveTexture;
            _rowStyle.normal.textColor = new Color(0.95f, 0.96f, 0.98f, 1f);
            _rowStyle.hover.textColor = Color.white;
            _rowStyle.active.textColor = Color.white;
            _rowStyle.padding = new RectOffset(16, 12, 0, 0);

            _rowSelectedStyle = new GUIStyle(_rowStyle);
            _rowSelectedStyle.normal.background = _rowSelectedTexture;
            _rowSelectedStyle.hover.background = _rowSelectedTexture;
            _rowSelectedStyle.normal.textColor = new Color(1f, 0.83f, 0.47f, 1f);
            _rowSelectedStyle.hover.textColor = new Color(1f, 0.88f, 0.55f, 1f);

            _buttonStyle = NewTextStyle(17, FontStyle.Bold, TextAnchor.MiddleCenter);
            ConfigureButtonStates(_buttonStyle);
            _buttonStyle.padding = new RectOffset(10, 10, 4, 4);

            _smallButtonStyle = NewTextStyle(14, FontStyle.Normal, TextAnchor.MiddleCenter);
            ConfigureButtonStates(_smallButtonStyle);
            _smallButtonStyle.padding = new RectOffset(6, 6, 2, 2);

            _toastStyle = NewTextStyle(17, FontStyle.Normal, TextAnchor.MiddleLeft);
            _toastStyle.normal.textColor = Color.white;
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
    }
}
