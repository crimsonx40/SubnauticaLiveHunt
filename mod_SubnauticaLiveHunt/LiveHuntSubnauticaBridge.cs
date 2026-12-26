using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
using UnityEngine;

namespace LiveHuntSubnauticaBridge
{
    /// <summary>
    /// Live Hunt for Subnautica (v1.1.1) — BepInEx 5 Reflection Telemetry &amp; Universal Auto-Check Bridge
    /// Copyright (c) 2026 Crimson Gaming — All Rights Reserved (Free for Personal Use Only).
    ///
    /// Uses cached runtime reflection against Assembly-CSharp so this pre-compiled DLL works across
    /// Subnautica Living Large (2.0) and Legacy builds with zero compile-time Assembly-CSharp coupling.
    /// Writes atomic JSON every ~150 ms to %LocalAppData%\SubnauticaLiveHunt\telemetry.json.
    /// </summary>
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class LiveHuntSubnauticaPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.crimsongaming.subnauticalivehunt";
        public const string PluginName = "Live Hunt Subnautica Bridge";
        public const string PluginVersion = "1.1.1";

        private const float PollIntervalSec = 0.15f;
        private const float CollectionsIntervalSec = 1.0f;

        private float _nextWriteTime;
        private float _nextCollectionsTime;
        private float _lastDamageTime = -999f;
        private float _lastHealth = 100f;

        private string _telemetryPath;
        private string _telemetryTmpPath;

        private bool _reflectionResolved;
        private Assembly _gameAsm;

        // Cached reflected types & members
        private Type _tPlayer;
        private MemberInfo _mPlayerMain;
        private MethodInfo _mPlayerGetBiome;
        private MethodInfo _mPlayerGetDepth;
        private MethodInfo _mPlayerGetPDA;
        private MethodInfo _mPlayerGetMode;
        private MemberInfo _mPlayerCinematic;
        private MemberInfo _mPlayerLiveMixin;

        private Type _tLargeWorld;
        private MemberInfo _mLargeWorldMain;
        private MethodInfo _mLargeWorldGetBiome;

        private Type _tMainCameraControl;
        private MemberInfo _mMainCameraControlMain;
        private Type _tMainCamera;
        private MemberInfo _mMainCameraCam;

        private Type _tWaitScreen;
        private MemberInfo _mWaitScreenIsWaiting;
        private Type _tUGui;
        private MemberInfo _mUGuiIsInitialized;
        private Type _tIngameMenu;
        private MemberInfo _mIngameMenuMain;
        private MemberInfo _mIngameMenuSelected;
        private Type _tMainMenu;
        private MemberInfo _mMainMenuMain;
        private Type _tCameraDrone;
        private MemberInfo _mCameraDroneMain;

        private Type _tKnownTech;
        private MemberInfo _mKnownTechSet;
        private Type _tPdaScanner;
        private MemberInfo _mPdaScannerComplete;
        private Type _tInventory;
        private MemberInfo _mInventoryMain;
        private MemberInfo _mInventoryContainer;
        private MethodInfo _mInventoryGetHeldTool;
        private Type _tPdaLog;
        private MemberInfo _mPdaLogEntries;
        private Type _tPdaEncyclopedia;
        private MemberInfo _mPdaEncyclopediaEntries;
        private Type _tStoryGoalManager;
        private MemberInfo _mStoryGoalManagerMain;
        private MemberInfo _mStoryCompletedGoals;

        // Cached collection snapshots (refreshed every ~1s)
        private readonly HashSet<string> _unlockedTech = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _inventoryItems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _collectedPDAs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _storyGoals = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private void Awake()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string dir = Path.Combine(localAppData, "SubnauticaLiveHunt");
            Directory.CreateDirectory(dir);
            _telemetryPath = Path.Combine(dir, "telemetry.json");
            _telemetryTmpPath = _telemetryPath + ".tmp";

            Logger.LogInfo(PluginName + " v" + PluginVersion + " initialized -> " + _telemetryPath);

            // v1.1.1: write a first valid telemetry.json (inWorld: false) the moment the plugin wakes,
            // so the overlay flips to BRIDGE: LIVE as soon as BepInEx loads the bridge, even on the main menu.
            try { WriteTelemetry(); }
            catch (Exception ex) { Logger.LogWarning("LiveHunt initial telemetry write failed: " + ex.Message); }
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextWriteTime) return;
            _nextWriteTime = Time.unscaledTime + PollIntervalSec;

            try
            {
                if (!_reflectionResolved) ResolveReflection();
                WriteTelemetry();
            }
            catch (Exception ex)
            {
                Logger.LogDebug("LiveHunt telemetry tick skipped: " + ex.Message);
                // v1.1.1: never let a tick error stop the heartbeat file from being refreshed.
                try { WriteHeartbeatFallback(); } catch { }
            }
        }

        private void ResolveReflection()
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                string n = asm.GetName().Name;
                if (string.Equals(n, "Assembly-CSharp", StringComparison.OrdinalIgnoreCase))
                {
                    _gameAsm = asm;
                    break;
                }
            }
            if (_gameAsm == null) return;
            _reflectionResolved = true;

            _tPlayer = FindType("Player");
            if (_tPlayer != null)
            {
                _mPlayerMain = FindMember(_tPlayer, "main", true);
                _mPlayerGetBiome = _tPlayer.GetMethod("GetBiomeString", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null);
                _mPlayerGetDepth = _tPlayer.GetMethod("GetDepth", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null);
                _mPlayerGetPDA = _tPlayer.GetMethod("GetPDA", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null);
                _mPlayerGetMode = _tPlayer.GetMethod("GetMode", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null);
                _mPlayerCinematic = FindMember(_tPlayer, "cinematicModeActive", false);
                _mPlayerLiveMixin = FindMember(_tPlayer, "liveMixin", false);
            }

            _tLargeWorld = FindType("LargeWorld");
            if (_tLargeWorld != null)
            {
                _mLargeWorldMain = FindMember(_tLargeWorld, "main", true);
                _mLargeWorldGetBiome = _tLargeWorld.GetMethod("GetBiome", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, new[] { typeof(Vector3) }, null);
            }

            _tMainCameraControl = FindType("MainCameraControl");
            if (_tMainCameraControl != null) _mMainCameraControlMain = FindMember(_tMainCameraControl, "main", true);
            _tMainCamera = FindType("MainCamera");
            if (_tMainCamera != null) _mMainCameraCam = FindMember(_tMainCamera, "camera", true);

            _tWaitScreen = FindType("WaitScreen");
            if (_tWaitScreen != null) _mWaitScreenIsWaiting = FindMember(_tWaitScreen, "IsWaiting", true);
            _tUGui = FindType("uGUI");
            if (_tUGui != null) _mUGuiIsInitialized = FindMember(_tUGui, "isInitialized", true);

            _tIngameMenu = FindType("IngameMenu");
            if (_tIngameMenu != null)
            {
                _mIngameMenuMain = FindMember(_tIngameMenu, "main", true);
                _mIngameMenuSelected = FindMember(_tIngameMenu, "selected", false);
            }
            _tMainMenu = FindType("uGUI_MainMenu");
            if (_tMainMenu != null) _mMainMenuMain = FindMember(_tMainMenu, "main", true);
            _tCameraDrone = FindType("uGUI_CameraDrone");
            if (_tCameraDrone != null) _mCameraDroneMain = FindMember(_tCameraDrone, "main", true);

            _tKnownTech = FindType("KnownTech");
            if (_tKnownTech != null) _mKnownTechSet = FindMember(_tKnownTech, "knownTech", true);
            _tPdaScanner = FindType("PDAScanner");
            if (_tPdaScanner != null) _mPdaScannerComplete = FindMember(_tPdaScanner, "complete", true);

            _tInventory = FindType("Inventory");
            if (_tInventory != null)
            {
                _mInventoryMain = FindMember(_tInventory, "main", true);
                _mInventoryContainer = FindMember(_tInventory, "container", false);
                _mInventoryGetHeldTool = _tInventory.GetMethod("GetHeldTool", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null);
            }

            _tPdaLog = FindType("PDALog");
            if (_tPdaLog != null) _mPdaLogEntries = FindMember(_tPdaLog, "entries", true);
            _tPdaEncyclopedia = FindType("PDAEncyclopedia");
            if (_tPdaEncyclopedia != null) _mPdaEncyclopediaEntries = FindMember(_tPdaEncyclopedia, "entries", true);

            _tStoryGoalManager = FindType("Story.StoryGoalManager") ?? FindType("StoryGoalManager");
            if (_tStoryGoalManager != null)
            {
                _mStoryGoalManagerMain = FindMember(_tStoryGoalManager, "main", true);
                _mStoryCompletedGoals = FindMember(_tStoryGoalManager, "completedGoals", false);
            }

            Logger.LogInfo("LiveHunt reflection resolved: Player=" + (_tPlayer != null) + " LargeWorld=" + (_tLargeWorld != null) + " KnownTech=" + (_tKnownTech != null));
        }

        private Type FindType(string name)
        {
            if (_gameAsm == null) return null;
            try
            {
                var t = _gameAsm.GetType(name, false);
                if (t != null) return t;
            }
            catch { }
            return null;
        }

        private static MemberInfo FindMember(Type t, string name, bool isStatic)
        {
            if (t == null) return null;
            BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | (isStatic ? BindingFlags.Static : BindingFlags.Instance);
            var f = t.GetField(name, flags);
            if (f != null) return f;
            return t.GetProperty(name, flags);
        }

        private static object GetVal(MemberInfo m, object instance)
        {
            if (m == null) return null;
            try
            {
                var f = m as FieldInfo;
                if (f != null) return f.GetValue(instance);
                var p = m as PropertyInfo;
                if (p != null) return p.GetValue(instance, null);
            }
            catch { }
            return null;
        }

        private static bool IsUnityAlive(object obj)
        {
            if (obj == null) return false;
            var uo = obj as UnityEngine.Object;
            if (!object.ReferenceEquals(uo, null)) return uo != null;
            return true;
        }

        private void RefreshCollections()
        {
            _unlockedTech.Clear();
            _inventoryItems.Clear();
            _collectedPDAs.Clear();
            _storyGoals.Clear();

            try
            {
                var kt = GetVal(_mKnownTechSet, null) as IEnumerable;
                if (kt != null)
                {
                    foreach (var item in kt)
                        if (item != null) _unlockedTech.Add(item.ToString());
                }
            }
            catch { }

            try
            {
                var sc = GetVal(_mPdaScannerComplete, null) as IEnumerable;
                if (sc != null)
                {
                    foreach (var item in sc)
                        if (item != null) _unlockedTech.Add(item.ToString());
                }
            }
            catch { }

            try
            {
                var invMain = GetVal(_mInventoryMain, null);
                if (IsUnityAlive(invMain))
                {
                    var container = GetVal(_mInventoryContainer, invMain) as IEnumerable;
                    if (container != null)
                    {
                        foreach (var invItem in container)
                        {
                            if (invItem == null) continue;
                            var itemProp = invItem.GetType().GetProperty("item", BindingFlags.Public | BindingFlags.Instance);
                            var pickupable = itemProp != null ? itemProp.GetValue(invItem, null) : null;
                            if (pickupable == null) continue;
                            var getTt = pickupable.GetType().GetMethod("GetTechType", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
                            var tt = getTt != null ? getTt.Invoke(pickupable, null) : null;
                            if (tt != null) _inventoryItems.Add(tt.ToString());
                        }
                    }
                }
            }
            catch { }

            try
            {
                var logDict = GetVal(_mPdaLogEntries, null) as IDictionary;
                if (logDict != null)
                {
                    foreach (var k in logDict.Keys)
                        if (k != null) _collectedPDAs.Add(k.ToString());
                }
            }
            catch { }

            try
            {
                var encDict = GetVal(_mPdaEncyclopediaEntries, null) as IDictionary;
                if (encDict != null)
                {
                    foreach (var k in encDict.Keys)
                        if (k != null) _collectedPDAs.Add(k.ToString());
                }
            }
            catch { }

            try
            {
                var sgm = GetVal(_mStoryGoalManagerMain, null);
                if (IsUnityAlive(sgm))
                {
                    var cg = GetVal(_mStoryCompletedGoals, sgm) as IEnumerable;
                    if (cg != null)
                    {
                        foreach (var g in cg)
                            if (g != null) _storyGoals.Add(g.ToString());
                    }
                }
            }
            catch { }
        }

        private void WriteTelemetry()
        {
            object playerObj = GetVal(_mPlayerMain, null);
            var playerComp = playerObj as Component;
            bool hasPlayer = IsUnityAlive(playerObj) && playerComp != null;

            bool inLoading = false;
            bool inMenu = false;
            bool inWorld = false;
            bool inCinematic = false;
            bool inPda = false;
            bool inScanner = false;
            bool inDanger = false;

            try
            {
                object waiting = GetVal(_mWaitScreenIsWaiting, null);
                object uguiInit = GetVal(_mUGuiIsInitialized, null);
                if (waiting is bool && (bool)waiting) inLoading = true;
                if (uguiInit is bool && !(bool)uguiInit) inLoading = true;
            }
            catch { }

            // v1.1.1: once Player.main is alive the diver is spawned in-world, so a stale wait-screen /
            // uGUI-init flag must not keep the bridge locked in "loading" (which zeroed position tracking).
            if (hasPlayer) inLoading = false;

            try
            {
                var igm = GetVal(_mIngameMenuMain, null) as Behaviour;
                if (IsUnityAlive(igm))
                {
                    object sel = GetVal(_mIngameMenuSelected, igm);
                    // v1.1.1: IngameMenu.main stays active/enabled on the HUD while swimming, so only the
                    // "selected" flag (pause menu actually open) means the player is in the menu.
                    if (sel is bool && (bool)sel) inMenu = true;
                }
                var mm = GetVal(_mMainMenuMain, null) as Component;
                if (IsUnityAlive(mm) && mm.gameObject != null && mm.gameObject.activeInHierarchy) inMenu = true;
            }
            catch { }

            float x = 0f, y = 0f, z = 0f, depth = 0f, heading = 0f;
            string biome = "Safe Shallows";

            if (hasPlayer && !inLoading)
            {
                var playerBeh = playerObj as Behaviour;
                inWorld = !inMenu && (playerBeh == null || playerBeh.isActiveAndEnabled);

                Vector3 pos = playerComp.transform.position;
                x = pos.x;
                y = pos.y;
                z = pos.z;

                try
                {
                    if (_mPlayerGetDepth != null)
                    {
                        object dObj = _mPlayerGetDepth.Invoke(playerObj, null);
                        if (dObj is float) depth = Mathf.Max(0f, (float)dObj);
                        else depth = Mathf.Max(0f, -y);
                    }
                    else depth = Mathf.Max(0f, -y);
                }
                catch { depth = Mathf.Max(0f, -y); }

                try
                {
                    Vector3 fwd = playerComp.transform.forward;
                    var mcc = GetVal(_mMainCameraControlMain, null) as Component;
                    if (IsUnityAlive(mcc))
                    {
                        fwd = mcc.transform.forward;
                    }
                    else
                    {
                        var mc = GetVal(_mMainCameraCam, null) as Component;
                        if (IsUnityAlive(mc)) fwd = mc.transform.forward;
                        else if (Camera.main != null) fwd = Camera.main.transform.forward;
                    }
                    float deg = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
                    heading = (deg + 360f) % 360f;
                }
                catch { }

                try
                {
                    string b = null;
                    if (_mPlayerGetBiome != null)
                        b = _mPlayerGetBiome.Invoke(playerObj, null) as string;
                    if (string.IsNullOrEmpty(b) && _mLargeWorldGetBiome != null)
                    {
                        var lw = GetVal(_mLargeWorldMain, null);
                        if (IsUnityAlive(lw))
                            b = _mLargeWorldGetBiome.Invoke(lw, new object[] { pos }) as string;
                    }
                    if (!string.IsNullOrEmpty(b)) biome = b;
                }
                catch { }

                try
                {
                    object cin = GetVal(_mPlayerCinematic, playerObj);
                    if (cin is bool && (bool)cin) inCinematic = true;
                    if (!inCinematic && _mPlayerGetMode != null)
                    {
                        object mode = _mPlayerGetMode.Invoke(playerObj, null);
                        if (mode != null && string.Equals(mode.ToString(), "LockedPiloting", StringComparison.OrdinalIgnoreCase))
                            inCinematic = true;
                    }
                }
                catch { }

                try
                {
                    if (_mPlayerGetPDA != null)
                    {
                        object pda = _mPlayerGetPDA.Invoke(playerObj, null);
                        if (IsUnityAlive(pda))
                        {
                            var mInUse = FindMember(pda.GetType(), "isInUse", false);
                            object iu = GetVal(mInUse, pda);
                            if (iu is bool && (bool)iu) inPda = true;
                        }
                    }
                }
                catch { }

                try
                {
                    var invMain = GetVal(_mInventoryMain, null);
                    if (IsUnityAlive(invMain) && _mInventoryGetHeldTool != null)
                    {
                        object held = _mInventoryGetHeldTool.Invoke(invMain, null);
                        if (held != null && string.Equals(held.GetType().Name, "ScannerTool", StringComparison.OrdinalIgnoreCase))
                            inScanner = true;
                    }
                    var drone = GetVal(_mCameraDroneMain, null) as Component;
                    if (IsUnityAlive(drone) && drone.gameObject != null && drone.gameObject.activeInHierarchy)
                        inScanner = true;
                }
                catch { }

                try
                {
                    object lm = GetVal(_mPlayerLiveMixin, playerObj);
                    if (IsUnityAlive(lm))
                    {
                        var mHealth = FindMember(lm.GetType(), "health", false);
                        object hObj = GetVal(mHealth, lm);
                        if (hObj is float)
                        {
                            float h = (float)hObj;
                            if (h < _lastHealth - 0.5f) _lastDamageTime = Time.unscaledTime;
                            _lastHealth = h;
                            bool recentHit = (Time.unscaledTime - _lastDamageTime) < 6.0f;
                            inDanger = recentHit || h < 35f;
                        }
                    }
                }
                catch { }

                if (Time.unscaledTime >= _nextCollectionsTime)
                {
                    _nextCollectionsTime = Time.unscaledTime + CollectionsIntervalSec;
                    RefreshCollections();
                }
            }

            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder(4096);
            sb.Append('{');
            sb.Append("\"version\":\"1.1.1\",");
            sb.Append("\"ts\":\"") .Append(DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", inv)).Append("\",");
            sb.Append("\"inWorld\":").Append(B(inWorld)).Append(',');
            sb.Append("\"inMenu\":").Append(B(inMenu)).Append(',');
            sb.Append("\"inLoading\":").Append(B(inLoading)).Append(',');
            sb.Append("\"inCinematic\":").Append(B(inCinematic)).Append(',');
            sb.Append("\"inPda\":").Append(B(inPda)).Append(',');
            sb.Append("\"inScanner\":").Append(B(inScanner)).Append(',');
            sb.Append("\"inDanger\":").Append(B(inDanger)).Append(',');
            sb.Append("\"x\":").Append(x.ToString("0.##", inv)).Append(',');
            sb.Append("\"y\":").Append(y.ToString("0.##", inv)).Append(',');
            sb.Append("\"z\":").Append(z.ToString("0.##", inv)).Append(',');
            sb.Append("\"depth\":").Append(Mathf.RoundToInt(depth)).Append(',');
            sb.Append("\"heading\":").Append(heading.ToString("0.#", inv)).Append(',');
            sb.Append("\"biome\":\"").Append(Esc(biome)).Append("\",");
            sb.Append("\"unlockedTech\":"); AppendStringArray(sb, _unlockedTech); sb.Append(',');
            sb.Append("\"inventoryItems\":"); AppendStringArray(sb, _inventoryItems); sb.Append(',');
            sb.Append("\"collectedPDAs\":"); AppendStringArray(sb, _collectedPDAs); sb.Append(',');
            sb.Append("\"storyGoals\":"); AppendStringArray(sb, _storyGoals);
            sb.Append('}');

            File.WriteAllText(_telemetryTmpPath, sb.ToString(), Encoding.UTF8);
            if (File.Exists(_telemetryPath))
                File.Replace(_telemetryTmpPath, _telemetryPath, null);
            else
                File.Move(_telemetryTmpPath, _telemetryPath);
        }

        // Minimal heartbeat written if a telemetry tick throws, so telemetry.json stays fresh (<5 s).
        private void WriteHeartbeatFallback()
        {
            if (string.IsNullOrEmpty(_telemetryPath)) return;
            var inv = CultureInfo.InvariantCulture;
            string json = "{\"version\":\"1.1.1\",\"ts\":\"" + DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", inv) +
                "\",\"inWorld\":false,\"inMenu\":false,\"inLoading\":false,\"inCinematic\":false,\"inPda\":false,\"inScanner\":false,\"inDanger\":false," +
                "\"x\":0,\"y\":0,\"z\":0,\"depth\":0,\"heading\":0,\"biome\":\"\",\"unlockedTech\":[],\"inventoryItems\":[],\"collectedPDAs\":[],\"storyGoals\":[]}";
            File.WriteAllText(_telemetryPath, json, Encoding.UTF8);
        }

        private static string B(bool v) { return v ? "true" : "false"; }

        private static string Esc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", " ");
        }

        private static void AppendStringArray(StringBuilder sb, IEnumerable<string> items)
        {
            sb.Append('[');
            bool first = true;
            foreach (var it in items)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append('"').Append(Esc(it)).Append('"');
            }
            sb.Append(']');
        }
    }
}
