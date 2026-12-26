using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using KSP.UI.Screens;
using UnityEngine;

namespace IVAHeadMove
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class IVAHeadMoveAddon : MonoBehaviour
    {
        private const float MaxOffset = 0.50f;
        private const float MoveSpeed = 0.35f;
        private const int WindowId = 84729103;

        private string settingsPath;
        private readonly Dictionary<string, Vector3> savedSeatOffsets = new Dictionary<string, Vector3>(StringComparer.Ordinal);

        private Vector3 currentOffset = Vector3.zero;
        private string activeSeatKey = "";
        private Transform lastParent;
        private Vector3 lastBaseLocalPos = Vector3.zero;
        private Vector3 lastWrittenLocalPos = Vector3.zero;
        private bool hasWrittenOffset = false;

        private ApplicationLauncherButton toolbarButton;
        private Texture2D buttonTex;
        private bool showWindow = false;
        private Rect windowRect = new Rect(140f, 160f, 340f, 390f);
        private float uiScale = 1.25f;

        private ScreenMessage activeHint;
        private float lastHintTime = -10f;

        private GUIStyle labelStyle;
        private GUIStyle titleStyle;
        private GUIStyle buttonStyle;
        private GUIStyle valueStyle;
        private GUIStyle hintStyle;
        private bool stylesReady = false;
        private float lastStyleScale = -1f;

        public void Awake()
        {
            settingsPath = Path.Combine(KSPUtil.ApplicationRootPath, "GameData", "IVAHeadMove", "Settings.cfg");
            LoadSettings();
        }

        public void Start()
        {
            GameEvents.onGUIApplicationLauncherReady.Add(AddToolbarButton);
            GameEvents.onGUIApplicationLauncherDestroyed.Add(RemoveToolbarButton);
            GameEvents.onGameSceneSwitchRequested.Add(OnSceneSwitch);
            if (ApplicationLauncher.Ready)
            {
                AddToolbarButton();
            }
        }

        public void OnDestroy()
        {
            GameEvents.onGUIApplicationLauncherReady.Remove(AddToolbarButton);
            GameEvents.onGUIApplicationLauncherDestroyed.Remove(RemoveToolbarButton);
            GameEvents.onGameSceneSwitchRequested.Remove(OnSceneSwitch);
            RestoreCameraBase();
            RemoveToolbarButton();
            if (buttonTex != null)
            {
                Destroy(buttonTex);
                buttonTex = null;
            }
        }

        private void OnSceneSwitch(GameEvents.FromToAction<GameScenes, GameScenes> data)
        {
            RestoreCameraBase();
            showWindow = false;
            SaveSettings();
        }

        private void AddToolbarButton()
        {
            if (toolbarButton != null || ApplicationLauncher.Instance == null)
                return;

            buttonTex = CreateIconTexture();
            toolbarButton = ApplicationLauncher.Instance.AddModApplication(
                () => showWindow = true,
                () => showWindow = false,
                null,
                null,
                null,
                null,
                ApplicationLauncher.AppScenes.FLIGHT,
                buttonTex);
        }

        private void RemoveToolbarButton()
        {
            if (toolbarButton != null && ApplicationLauncher.Instance != null)
            {
                ApplicationLauncher.Instance.RemoveModApplication(toolbarButton);
                toolbarButton = null;
            }
        }

        private static Texture2D CreateIconTexture()
        {
            const int size = 38;
            var tex = new Texture2D(size, size, TextureFormat.ARGB32, false);
            var bg = new Color32(22, 42, 74, 255);
            var border = new Color32(90, 155, 235, 255);
            var fg = new Color32(240, 248, 255, 255);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool isBorder = x <= 1 || x >= size - 2 || y <= 1 || y >= size - 2;
                    tex.SetPixel(x, y, isBorder ? border : bg);
                }
            }

            // Center vertical shaft
            for (int y = 10; y <= 27; y++)
            {
                for (int x = 17; x <= 20; x++)
                    tex.SetPixel(x, y, fg);
            }
            // Up arrow head
            for (int i = 0; i <= 6; i++)
            {
                int y = 30 - i;
                for (int x = 18 - i; x <= 19 + i; x++)
                    tex.SetPixel(x, y, fg);
            }
            // Down arrow head
            for (int i = 0; i <= 6; i++)
            {
                int y = 7 + i;
                for (int x = 18 - i; x <= 19 + i; x++)
                    tex.SetPixel(x, y, fg);
            }

            tex.Apply();
            return tex;
        }

        private bool IsIvaActive(out InternalCamera intCam, out Transform camTransform)
        {
            intCam = InternalCamera.Instance;
            camTransform = null;

            if (CameraManager.Instance == null || CameraManager.Instance.currentCameraMode != CameraManager.CameraMode.IVA)
                return false;

            if (intCam == null || !intCam.isActive || !intCam.enabled)
                return false;

            camTransform = intCam.transform;
            if (camTransform == null)
                return false;

            // FreeIva compatibility: unbuckled camera is detached from InternalModel seat transform
            if (camTransform.parent == null || camTransform.GetComponentInParent<InternalModel>() == null)
                return false;

            return true;
        }

        private static string GetSeatKey(Transform camTransform)
        {
            if (camTransform == null)
                return "unknown";

            InternalModel model = camTransform.GetComponentInParent<InternalModel>();
            string partName = model != null && model.part != null && model.part.partInfo != null
                ? model.part.partInfo.name
                : "unknownPart";
            string parentName = camTransform.parent != null ? camTransform.parent.name : "noParent";
            return partName + "::" + parentName;
        }

        private static bool IsTextInputFocused()
        {
            return GUIUtility.keyboardControl != 0 &&
                   UnityEngine.EventSystems.EventSystem.current != null &&
                   UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject != null;
        }

        private void RestoreCameraBase()
        {
            if (hasWrittenOffset && lastParent != null && InternalCamera.Instance != null && InternalCamera.Instance.transform != null)
            {
                Transform ct = InternalCamera.Instance.transform;
                if (ct.parent == lastParent)
                {
                    ct.localPosition = lastBaseLocalPos;
                }
            }
            hasWrittenOffset = false;
            lastParent = null;
        }

        public void Update()
        {
            if (!IsIvaActive(out _, out Transform camTransform))
            {
                if (hasWrittenOffset)
                {
                    hasWrittenOffset = false;
                    lastParent = null;
                }
                return;
            }

            string seatKey = GetSeatKey(camTransform);
            if (!string.Equals(seatKey, activeSeatKey, StringComparison.Ordinal))
            {
                activeSeatKey = seatKey;
                if (savedSeatOffsets.TryGetValue(seatKey, out Vector3 stored))
                    currentOffset = ClampOffset(stored);
                else
                    currentOffset = Vector3.zero;
                hasWrittenOffset = false;
                lastParent = null;
            }

            if (IsTextInputFocused())
                return;

            bool alt = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            float step = MoveSpeed * Time.unscaledDeltaTime;
            bool changed = false;

            if (Input.GetKeyDown(KeyCode.Home))
            {
                currentOffset = Vector3.zero;
                changed = true;
            }
            else
            {
                if (!alt)
                {
                    if (Input.GetKey(KeyCode.PageUp)) { currentOffset.y += step; changed = true; }
                    if (Input.GetKey(KeyCode.PageDown)) { currentOffset.y -= step; changed = true; }
                }
                else
                {
                    if (Input.GetKey(KeyCode.UpArrow)) { currentOffset.y += step; changed = true; }
                    if (Input.GetKey(KeyCode.DownArrow)) { currentOffset.y -= step; changed = true; }
                    if (Input.GetKey(KeyCode.RightArrow)) { currentOffset.x += step; changed = true; }
                    if (Input.GetKey(KeyCode.LeftArrow)) { currentOffset.x -= step; changed = true; }
                    if (Input.GetKey(KeyCode.PageUp)) { currentOffset.z += step; changed = true; }
                    if (Input.GetKey(KeyCode.PageDown)) { currentOffset.z -= step; changed = true; }
                }
            }

            if (changed)
            {
                currentOffset = ClampOffset(currentOffset);
                PostHint();
            }
        }

        public void LateUpdate()
        {
            if (!IsIvaActive(out _, out Transform camTransform))
            {
                hasWrittenOffset = false;
                lastParent = null;
                return;
            }

            Transform curParent = camTransform.parent;
            Vector3 curLocal = camTransform.localPosition;

            if (!hasWrittenOffset || curParent != lastParent || (curLocal - lastWrittenLocalPos).sqrMagnitude > 1e-8f)
            {
                lastBaseLocalPos = curLocal;
                lastParent = curParent;
            }

            if (currentOffset.sqrMagnitude > 1e-10f)
            {
                Vector3 finalLocal = lastBaseLocalPos + currentOffset;
                camTransform.localPosition = finalLocal;
                lastWrittenLocalPos = finalLocal;
                hasWrittenOffset = true;
            }
            else if (hasWrittenOffset)
            {
                camTransform.localPosition = lastBaseLocalPos;
                hasWrittenOffset = false;
            }
        }

        private static Vector3 ClampOffset(Vector3 v)
        {
            return new Vector3(
                Mathf.Clamp(v.x, -MaxOffset, MaxOffset),
                Mathf.Clamp(v.y, -MaxOffset, MaxOffset),
                Mathf.Clamp(v.z, -MaxOffset, MaxOffset));
        }

        private void PostHint()
        {
            if (Time.unscaledTime - lastHintTime < 0.08f)
                return;
            lastHintTime = Time.unscaledTime;

            string msg = $"IVA 视角  高 {currentOffset.y * 100f:+0;-0;0}cm | 左右 {currentOffset.x * 100f:+0;-0;0}cm | 前后 {currentOffset.z * 100f:+0;-0;0}cm";
            if (activeHint != null)
            {
                ScreenMessages.RemoveMessage(activeHint);
            }
            activeHint = ScreenMessages.PostScreenMessage(msg, 1.5f, ScreenMessageStyle.UPPER_CENTER);
        }

        private void EnsureStyles()
        {
            if (stylesReady && Mathf.Abs(lastStyleScale - uiScale) < 0.001f)
                return;

            lastStyleScale = uiScale;
            stylesReady = true;

            int fontSize = Mathf.RoundToInt(13f * uiScale);
            int titleFontSize = Mathf.RoundToInt(14f * uiScale);

            titleStyle = new GUIStyle(HighLogic.Skin.window)
            {
                fontSize = titleFontSize,
                fontStyle = FontStyle.Bold,
            };
            labelStyle = new GUIStyle(HighLogic.Skin.label)
            {
                fontSize = fontSize,
                wordWrap = true,
            };
            valueStyle = new GUIStyle(HighLogic.Skin.label)
            {
                fontSize = fontSize,
                alignment = TextAnchor.MiddleRight,
                fontStyle = FontStyle.Bold,
            };
            buttonStyle = new GUIStyle(HighLogic.Skin.button)
            {
                fontSize = fontSize,
                padding = new RectOffset(6, 6, 4, 4),
            };
            hintStyle = new GUIStyle(HighLogic.Skin.label)
            {
                fontSize = Mathf.Max(11, fontSize - 2),
                wordWrap = true,
                normal = { textColor = new Color(0.78f, 0.86f, 0.96f) },
            };
        }

        public void OnGUI()
        {
            if (!showWindow)
                return;

            EnsureStyles();

            float w = 310f * uiScale;
            float h = 360f * uiScale;
            windowRect.width = w;
            windowRect.height = h;
            windowRect.x = Mathf.Clamp(windowRect.x, 0f, Screen.width - w);
            windowRect.y = Mathf.Clamp(windowRect.y, 0f, Screen.height - h);

            GUI.skin = HighLogic.Skin;
            windowRect = GUILayout.Window(WindowId, windowRect, DrawWindow, "IVA 舱内视角微调", titleStyle);
        }

        private void DrawWindow(int id)
        {
            bool iva = IsIvaActive(out _, out _);

            if (!iva)
            {
                GUILayout.Label("请先按 C 进入舱内 IVA 视角（若已用 FreeIva 离座，请先回到座位）。", labelStyle);
                GUILayout.Space(8f * uiScale);
            }

            DrawAxisRow("上下高度 (Y)", ref currentOffset.y);
            DrawAxisRow("左右平移 (X)", ref currentOffset.x);
            DrawAxisRow("前后凑近 (Z)", ref currentOffset.z);

            GUILayout.Space(6f * uiScale);
            GUILayout.Label("快捷姿势：", labelStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("标准坐姿", buttonStyle))
            {
                currentOffset = Vector3.zero;
                PostHint();
            }
            if (GUILayout.Button("俯看 MFD", buttonStyle))
            {
                currentOffset = new Vector3(0f, -0.10f, 0.12f);
                PostHint();
            }
            if (GUILayout.Button("平视 HUD", buttonStyle))
            {
                currentOffset = new Vector3(0f, 0.08f, 0.05f);
                PostHint();
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(6f * uiScale);
            GUILayout.BeginHorizontal();
            GUI.enabled = !string.IsNullOrEmpty(activeSeatKey);
            if (GUILayout.Button("保存为本座默认", buttonStyle))
            {
                savedSeatOffsets[activeSeatKey] = currentOffset;
                SaveSettings();
                ScreenMessages.PostScreenMessage("[IVA视角] 已保存本座位默认视角", 2.5f, ScreenMessageStyle.UPPER_CENTER);
            }
            if (GUILayout.Button("清除本座记忆", buttonStyle))
            {
                savedSeatOffsets.Remove(activeSeatKey);
                currentOffset = Vector3.zero;
                SaveSettings();
                ScreenMessages.PostScreenMessage("[IVA视角] 已清除本座位默认视角", 2.5f, ScreenMessageStyle.UPPER_CENTER);
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            GUILayout.Space(6f * uiScale);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"界面缩放 {uiScale:0.00}×", labelStyle, GUILayout.Width(105f * uiScale));
            float newScale = GUILayout.HorizontalSlider(uiScale, 1.0f, 1.6f);
            if (Mathf.Abs(newScale - uiScale) > 0.01f)
            {
                uiScale = Mathf.Round(newScale * 20f) / 20f;
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4f * uiScale);
            GUILayout.Label("快捷键（仅 IVA 生效）：\n• 上下高度：PageUp / PageDown 或 Alt+↑/↓\n• 左右平移：Alt+←/→\n• 前后凑近：Alt+PageUp / PageDown\n• 一键复位：Home", hintStyle);

            GUI.DragWindow();
        }

        private void DrawAxisRow(string label, ref float value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, labelStyle, GUILayout.Width(110f * uiScale));
            if (GUILayout.Button("-", buttonStyle, GUILayout.Width(28f * uiScale)))
            {
                value = Mathf.Clamp(value - 0.05f, -MaxOffset, MaxOffset);
                PostHint();
            }
            if (GUILayout.Button("+", buttonStyle, GUILayout.Width(28f * uiScale)))
            {
                value = Mathf.Clamp(value + 0.05f, -MaxOffset, MaxOffset);
                PostHint();
            }
            GUILayout.Label($"{value * 100f:+0.0;-0.0;0.0} cm", valueStyle);
            GUILayout.EndHorizontal();

            float nv = GUILayout.HorizontalSlider(value, -MaxOffset, MaxOffset);
            if (Mathf.Abs(nv - value) > 0.0005f)
            {
                value = nv;
                PostHint();
            }
        }

        private void LoadSettings()
        {
            savedSeatOffsets.Clear();
            try
            {
                if (!File.Exists(settingsPath))
                    return;

                ConfigNode root = ConfigNode.Load(settingsPath);
                if (root == null)
                    return;

                string scaleStr = root.GetValue("uiScale");
                if (!string.IsNullOrEmpty(scaleStr) && float.TryParse(scaleStr, NumberStyles.Float, CultureInfo.InvariantCulture, out float sc))
                    uiScale = Mathf.Clamp(sc, 1.0f, 1.6f);

                string xStr = root.GetValue("winX");
                string yStr = root.GetValue("winY");
                if (float.TryParse(xStr, NumberStyles.Float, CultureInfo.InvariantCulture, out float wx))
                    windowRect.x = wx;
                if (float.TryParse(yStr, NumberStyles.Float, CultureInfo.InvariantCulture, out float wy))
                    windowRect.y = wy;

                ConfigNode[] seats = root.GetNodes("SEAT");
                for (int i = 0; i < seats.Length; i++)
                {
                    string key = seats[i].GetValue("key");
                    string off = seats[i].GetValue("offset");
                    if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(off))
                        continue;
                    string[] parts = off.Split(',');
                    if (parts.Length == 3 &&
                        float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float ox) &&
                        float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float oy) &&
                        float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float oz))
                    {
                        savedSeatOffsets[key] = ClampOffset(new Vector3(ox, oy, oz));
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[IVAHeadMove] LoadSettings failed: " + ex.Message);
            }
        }

        private void SaveSettings()
        {
            try
            {
                string dir = Path.GetDirectoryName(settingsPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                var root = new ConfigNode("IVAHeadMoveSettings");
                root.AddValue("uiScale", uiScale.ToString("0.00", CultureInfo.InvariantCulture));
                root.AddValue("winX", windowRect.x.ToString("0.#", CultureInfo.InvariantCulture));
                root.AddValue("winY", windowRect.y.ToString("0.#", CultureInfo.InvariantCulture));

                foreach (var kv in savedSeatOffsets)
                {
                    ConfigNode s = root.AddNode("SEAT");
                    s.AddValue("key", kv.Key);
                    s.AddValue("offset", string.Format(
                        CultureInfo.InvariantCulture,
                        "{0:0.####},{1:0.####},{2:0.####}",
                        kv.Value.x, kv.Value.y, kv.Value.z));
                }

                root.Save(settingsPath);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[IVAHeadMove] SaveSettings failed: " + ex.Message);
            }
        }
    }
}
