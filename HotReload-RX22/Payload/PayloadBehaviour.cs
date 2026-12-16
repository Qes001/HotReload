// SPDX-License-Identifier: GPL-3.0-only
// HotReload - Koikatu runtime zipmod hot reload
// Copyright (C) 2026 As-sin
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License version 3 as
// published by the Free Software Foundation. See LICENSE for details.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace HotReload.Payload
{
    /// <summary>
    /// 界面与按键。Ctrl+F7 开关窗口（固定）。
    /// 属于"可丢弃"部分，payload 重载时整个重建。
    /// 布局：自绘标题栏 + 大块日志区 + 底部操作行；「设置」页里可以自己绑快捷键。
    /// </summary>
    internal class PayloadBehaviour : MonoBehaviour
    {
        const int WindowId = 0x48524C44;
        const float WindowWidth = 440f;
        const float WindowHeight = 512f;
        const float TitleHeight = 26f;
        const float Pad = 8f;

        // 英文标签比中文长，列宽/按钮宽按当前语言给，避免折行和挤在一起
        static float RowLabelW { get { return Lang.English ? 88f : 56f; } }
        static float ActionBtnW { get { return Lang.English ? 54f : 56f; } }
        static float HotkeyNameW { get { return Lang.English ? 128f : 84f; } }

        static Font _font;

        Rect _rect = new Rect(90f, 60f, WindowWidth, WindowHeight);
        bool _visible;
        bool _collapsed;
        bool _dragging;
        bool _guiErrorReported;
        string _guidText = "";
        Vector2 _scroll;
        int _lastLogCount;

        // 0 = 主界面，1 = 快捷键设置，2 = guid 搜索
        int _page;
        bool _capturing;
        HotkeyAction _captureTarget;
        Vector2 _settingsScroll;

        // 刚录完键的那一帧不响应，免得同一个按键顺手把动作也触发了
        int _suppressFrame = -1;

        // 「设置」页点了接口开关，留到 Update 里启停（-1 无，0 关，1 开）
        int _apiToggle = -1;

        // guid 搜索页
        const string SearchFocusName = "HotReload.SearchField";
        const int SearchLimit = 300;      // 单次搜索最多收 300 条，靠分页翻
        const int SearchPageSize = 20;    // 一页画 20 行，别让一帧塞几百个控件
        string _searchText = "";
        Vector2 _searchScroll;
        List<SideloaderBridge.GuidEntry> _searchAll;
        List<SideloaderBridge.GuidEntry> _searchHits;
        bool _searchTruncated;
        int _searchPage;
        bool _focusSearch;                // 进搜索页时把光标丢进输入框

        // 换页也放到 Update 里做，避免在 OnGUI 中途改结构（Layout 与 Repaint 对不上）
        int _pageWant = -1;

        GUIStyle _windowStyle, _titleStyle, _labelStyle, _hintStyle, _boxStyle, _smallStyle, _buttonStyle, _fieldStyle,
            _toggleStyle, _resultStyle;
        Texture2D _texWindow, _texBox, _texButton, _texButtonHover, _texButtonActive, _texField;

        // 所有 GUILayout 文案都过一遍语言表；日志另走片段翻译。
        // Lang.Gui 加 \u180e 前缀，让 XUnity.AutoTranslator 别把英文再翻回中文。
        static void L(string text, GUIStyle style, params GUILayoutOption[] options)
        {
            GUILayout.Label(Lang.Gui(Lang.T(text)), style, options);
        }

        static bool B(string text, GUIStyle style, params GUILayoutOption[] options)
        {
            return GUILayout.Button(Lang.Gui(Lang.T(text)), style, options);
        }

        void Awake()
        {
            // 刷新角色后要用协程等一帧，再让 MaterialEditor 恢复材质数据
            ContentHotReload.CoroutineStarter = StartCoroutine;
        }

        void Update()
        {
            // HTTP 接口的请求排在这里，回到主线程执行
            ApiServer.Pump();

            // 「设置」页点的接口开关，放到主线程的 Update 里启停，不在 OnGUI 里碰套接字
            if (_apiToggle >= 0)
            {
                bool apiOn = _apiToggle == 1;
                _apiToggle = -1;
                ApiServer.SetEnabled(apiOn);
            }

            // 换页请求（点「搜」/「返回」/ 选中某个 guid）在主线程这里生效
            if (_pageWant >= 0)
            {
                _page = _pageWant;
                _pageWant = -1;
                if (_page == 2)
                {
                    RefreshSearch();
                    _focusSearch = true;
                }
            }

            // Sideloader 可能比本插件晚加载，这里持续重试桥接
            ContentHotReload.Tick();

            // 录键过程中连窗口开关也不响应，否则按到 Ctrl+F7 会把窗口关掉
            if (!_capturing && HotkeyConfig.Get(HotkeyAction.ToggleWindow).IsDown())
            {
                _visible = !_visible;
                _guiErrorReported = false;
                if (!_visible)
                {
                    _dragging = false;
                    _capturing = false;
                    InputBlock.Clear();
                }
            }

            InputBlock.Visible = _visible;
            InputBlock.WindowRect = _rect;
            InputBlock.Dragging = _dragging;

            if (!_visible) return;

            // 录键中、设置页里、正在文本框输入，或者刚录完的那一帧，都不响应快捷键
            if (_capturing) return;
            if (_page != 0) return;
            if (Time.frameCount <= _suppressFrame) return;
            if (GUIUtility.keyboardControl != 0) return;

            HandleHotkeys();
        }

        /// <summary>用户自己绑的快捷键（默认都没绑，所以默认不会有任何动作）。</summary>
        void HandleHotkeys()
        {
            if (HotkeyConfig.Get(HotkeyAction.Release).IsDown())
            {
                ContentHotReload.Release(_guidText);
                return;
            }
            if (HotkeyConfig.Get(HotkeyAction.Reload).IsDown())
            {
                ContentHotReload.Reload();
                return;
            }
            if (HotkeyConfig.Get(HotkeyAction.Rescan).IsDown())
            {
                ContentHotReload.Rescan();
                return;
            }
            if (HotkeyConfig.Get(HotkeyAction.ClearLog).IsDown())
            {
                ContentHotReload.ClearLog();
                _lastLogCount = 0;
                return;
            }
            if (HotkeyConfig.Get(HotkeyAction.ExportLog).IsDown())
            {
                ContentHotReload.ExportLog();
            }
        }

        void OnGUI()
        {
            if (!_visible) return;

            var ev = Event.current;

            // 录键：拿 IMGUI 的 KeyDown 事件，能带上 Ctrl/Alt/Shift 状态
            if (_capturing && ev != null && ev.type == EventType.KeyDown)
            {
                CaptureKey(ev);
                return;
            }

            // 用 IMGUI 事件里的真实鼠标位置喂给 InputBlock，
            // 否则 mousePosition 被冻结后就没法判断鼠标什么时候离开窗口
            if (ev != null && ev.type != EventType.Used)
                InputBlock.RawMouse = new Vector3(ev.mousePosition.x, Screen.height - ev.mousePosition.y, 0f);

            EnsureStyle();
            var oldFont = GUI.skin.font;
            if (_font != null) GUI.skin.font = _font;

            try
            {
                _rect = GUI.Window(WindowId, _rect, DrawWindow, "", _windowStyle);
                InputBlock.WindowRect = _rect;
            }
            catch (Exception e)
            {
                if (!_guiErrorReported)
                {
                    _guiErrorReported = true;
                    ContentHotReload.SayErr(Lang.T("界面异常: ") + e);
                }
            }
            finally
            {
                GUI.skin.font = oldFont;
            }
        }

        void CaptureKey(Event ev)
        {
            ev.Use();

            if (ev.keyCode == KeyCode.Escape)
            {
                _capturing = false;
                return;
            }
            if (Hotkey.IsModifierKey(ev.keyCode)) return;   // 只按修饰键不算

            HotkeyConfig.Set(_captureTarget, new Hotkey(ev.keyCode, ev.control, ev.alt, ev.shift));
            _capturing = false;
            _suppressFrame = Time.frameCount + 1;

            // 别让刚按的键继续落在输入框/按钮上
            GUIUtility.keyboardControl = 0;
        }

        void DrawWindow(int id)
        {
            // ---------- 标题栏 ----------
            var titleRect = new Rect(1f, 1f, _rect.width - 2f, TitleHeight);
            var dragRect = new Rect(28f, 1f, _rect.width - 80f, TitleHeight);
            GUI.Label(dragRect, Lang.Gui(Lang.T("HotReload  热重载  <size=10><color=#9aa0a6>v1.5.0 by Qes001</color></size>")), _titleStyle);

            // 左上角语言按钮：中 / EN 互切，选择写进 lang.txt
            if (GUI.Button(new Rect(4f, 4f, 22f, 18f), Lang.ButtonText, _smallStyle))
                Lang.Toggle();

            if (GUI.Button(new Rect(_rect.width - 50f, 4f, 20f, 18f), _collapsed ? "+" : "-", _smallStyle))
            {
                _collapsed = !_collapsed;
                _rect.height = _collapsed ? TitleHeight + 2f : WindowHeight;
            }

            if (GUI.Button(new Rect(_rect.width - 27f, 4f, 20f, 18f), "x", _smallStyle))
            {
                _visible = false;
                _dragging = false;
                _capturing = false;
                InputBlock.Clear();
                return;
            }

            // 只允许拖标题栏文字区，避免拖窗口时把模型一起拖了，也避开两侧按钮
            var e = Event.current;
            if (e.type == EventType.MouseDown && dragRect.Contains(e.mousePosition)) _dragging = true;
            else if (e.type == EventType.MouseUp) _dragging = false;
            InputBlock.Dragging = _dragging;

            if (!_collapsed)
            {
                GUI.DragWindow(dragRect);

                // ---------- 主体 ----------
                float bodyTop = TitleHeight + Pad;
                float bodyHeight = _rect.height - bodyTop - Pad;
                if (bodyHeight < 120f) bodyHeight = 120f;

                GUILayout.BeginArea(new Rect(Pad, bodyTop, _rect.width - Pad * 2f, bodyHeight));

                if (_page == 1)
                {
                    GUILayout.BeginVertical(_boxStyle, GUILayout.ExpandHeight(true));
                    _settingsScroll = GUILayout.BeginScrollView(_settingsScroll);
                    DrawSettings();
                    GUILayout.EndScrollView();
                    GUILayout.EndVertical();
                }
                else if (_page == 2)
                {
                    GUILayout.BeginVertical(_boxStyle, GUILayout.ExpandHeight(true));
                    _searchScroll = GUILayout.BeginScrollView(_searchScroll);
                    DrawGuidSearch();
                    GUILayout.EndScrollView();
                    GUILayout.EndVertical();
                }
                else
                {
                    // 日志区
                    GUILayout.BeginVertical(_boxStyle, GUILayout.ExpandHeight(true));
                    _scroll = GUILayout.BeginScrollView(_scroll);
                    var logs = ContentHotReload.Logs;
                    for (int i = 0; i < logs.Count; i++)
                        L(Lang.Log(logs[i]), _labelStyle);
                    GUILayout.EndScrollView();
                    GUILayout.EndVertical();

                    // 内容包
                    GUILayout.Space(4f);
                    GUILayout.BeginHorizontal();
                    L("内容包", _hintStyle, GUILayout.Width(RowLabelW));
                    _guidText = GUILayout.TextField(_guidText == null ? "" : _guidText, _fieldStyle,
                        GUILayout.Height(22f), GUILayout.ExpandWidth(true));
                    if (B("搜", _buttonStyle, GUILayout.Width(Lang.English ? 44f : 32f), GUILayout.Height(22f)))
                    {
                        _capturing = false;
                        _searchText = "";
                        _pageWant = 2;
                    }
                    GUILayout.EndHorizontal();

                    // 选项：默认只重载 unity3d
                    GUILayout.Space(2f);
                    GUILayout.BeginHorizontal();
                    L("选项", _hintStyle, GUILayout.Width(RowLabelW));
                    ContentHotReload.SetReloadLists(GUILayout.Toggle(ContentHotReload.ReloadLists,
                        Lang.Gui(Lang.T(" 表格/manifest")), _toggleStyle, GUILayout.Height(20f)));
                    GUILayout.EndHorizontal();
                }

                // 操作
                GUILayout.Space(4f);
                GUILayout.BeginHorizontal();
                L("操作", _hintStyle, GUILayout.Width(RowLabelW));
                GUILayout.FlexibleSpace();

                if (_page != 0)
                {
                    if (B("返回", _buttonStyle, GUILayout.Width(ActionBtnW), GUILayout.Height(26f)))
                    {
                        _pageWant = 0;
                        _capturing = false;
                    }
                }
                else
                {
                    if (B("释放", _buttonStyle, GUILayout.Width(ActionBtnW), GUILayout.Height(26f)))
                        ContentHotReload.Release(_guidText);
                    if (B("重载", _buttonStyle, GUILayout.Width(ActionBtnW), GUILayout.Height(26f)))
                        ContentHotReload.Reload();
                    if (B("检索", _buttonStyle, GUILayout.Width(ActionBtnW), GUILayout.Height(26f)))
                        ContentHotReload.Rescan();
                    if (B("清空", _buttonStyle, GUILayout.Width(ActionBtnW), GUILayout.Height(26f)))
                    {
                        ContentHotReload.ClearLog();
                        _lastLogCount = 0;
                    }
                    if (B("导出", _buttonStyle, GUILayout.Width(ActionBtnW), GUILayout.Height(26f)))
                        ContentHotReload.ExportLog();
                    if (B("设置", _buttonStyle, GUILayout.Width(ActionBtnW), GUILayout.Height(26f)))
                    {
                        _pageWant = 1;
                        _capturing = false;
                    }
                }

                GUILayout.EndHorizontal();

                GUILayout.EndArea();
            }

            // 日志自动滚到底
            if (_page == 0 && ContentHotReload.LogCount != _lastLogCount)
            {
                _lastLogCount = ContentHotReload.LogCount;
                _scroll.y = float.MaxValue;
            }
        }

        // ---------------------------------------------------------------- guid 搜索

        void RefreshSearch()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            _searchAll = SideloaderBridge.ListGuids();
            watch.Stop();

            _searchHits = null;
            _searchPage = 0;
            _searchTruncated = false;

            // 索引慢的话在日志里说一声，方便确认是不是包太多
            if (watch.ElapsedMilliseconds >= 200)
            {
                ContentHotReload.Say(Lang.F("guid 索引较慢: {0} 个 / {1} ms",
                    _searchAll.Count, watch.ElapsedMilliseconds));
            }
        }

        /// <summary>只在点「搜索」时跑一次，不跟着输入框逐字过滤。</summary>
        void RunSearch()
        {
            if (_searchAll == null) _searchAll = SideloaderBridge.ListGuids();

            var hits = new List<SideloaderBridge.GuidEntry>();
            var rest = new List<SideloaderBridge.GuidEntry>();
            _searchTruncated = false;

            var q = _searchText == null ? "" : _searchText.Trim();

            for (int i = 0; i < _searchAll.Count; i++)
            {
                var entry = _searchAll[i];
                if (!Matches(entry, q)) continue;

                // 前缀命中的排前面，其余按 guid 顺序跟在后面
                if (IsPrefix(entry, q)) hits.Add(entry);
                else rest.Add(entry);
            }

            if (hits.Count + rest.Count > SearchLimit)
            {
                _searchTruncated = true;
                int room = SearchLimit - hits.Count;
                if (room > 0) hits.AddRange(rest.GetRange(0, room));
            }
            else
            {
                hits.AddRange(rest);
            }

            _searchHits = hits;
            _searchPage = 0;
            _searchScroll = Vector2.zero;
        }

        static bool Matches(SideloaderBridge.GuidEntry entry, string q)
        {
            if (q.Length == 0) return true;
            if (!string.IsNullOrEmpty(entry.Guid) && entry.Guid.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return !string.IsNullOrEmpty(entry.File) && entry.File.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static bool IsPrefix(SideloaderBridge.GuidEntry entry, string q)
        {
            if (q.Length == 0) return true;
            if (!string.IsNullOrEmpty(entry.Guid) && entry.Guid.StartsWith(q, StringComparison.OrdinalIgnoreCase)) return true;
            return !string.IsNullOrEmpty(entry.File) && entry.File.StartsWith(q, StringComparison.OrdinalIgnoreCase);
        }

        void DrawGuidSearch()
        {
            L("输入 guid 或 zipmod 文件名的一部分，点「搜索」列出匹配项，点结果就直接填进「内容包」。", _labelStyle);
            GUILayout.Space(4f);

            GUILayout.BeginHorizontal();
            L("关键字", _hintStyle, GUILayout.Width(RowLabelW));

            // 输入时只记下来，不逐字过滤（包多的时候会卡）
            GUI.SetNextControlName(SearchFocusName);
            _searchText = GUILayout.TextField(_searchText == null ? "" : _searchText, _fieldStyle,
                GUILayout.Height(22f), GUILayout.ExpandWidth(true));

            if (_focusSearch)
            {
                GUI.FocusControl(SearchFocusName);
                _focusSearch = false;
            }

            if (B("搜索", _buttonStyle, GUILayout.Width(Lang.English ? 56f : 48f), GUILayout.Height(22f)))
                RunSearch();

            if (B("刷新", _buttonStyle, GUILayout.Width(Lang.English ? 56f : 44f), GUILayout.Height(22f)))
                RefreshSearch();

            GUILayout.EndHorizontal();

            GUILayout.Space(4f);

            if (_searchAll == null || _searchAll.Count == 0)
            {
                L("还没有 guid 索引：Sideloader 就绪后点「刷新」；或者回主界面点一次「检索」。", _labelStyle);
                return;
            }

            if (_searchHits == null)
            {
                L(Lang.F("共 {0} 个包。输入关键字后点「搜索」（留空会列出全部）。", _searchAll.Count), _labelStyle);
                return;
            }

            int total = _searchHits.Count;
            int pages = total == 0 ? 1 : (total + SearchPageSize - 1) / SearchPageSize;

            if (_searchPage >= pages) _searchPage = pages - 1;
            if (_searchPage < 0) _searchPage = 0;

            GUILayout.BeginHorizontal();
            L(Lang.F("共 {0} 个包，匹配 {1}", _searchAll.Count, total)
                + (_searchTruncated ? Lang.F("（只列前 {0} 条，多打几个字缩小范围）", SearchLimit) : ""),
                _hintStyle, GUILayout.ExpandWidth(true));

            GUI.enabled = _searchPage > 0;
            if (B("上一页", _smallStyle, GUILayout.Width(48f), GUILayout.Height(20f)))
            {
                _searchPage--;
                _searchScroll = Vector2.zero;
            }

            GUI.enabled = _searchPage < pages - 1;
            if (B("下一页", _smallStyle, GUILayout.Width(48f), GUILayout.Height(20f)))
            {
                _searchPage++;
                _searchScroll = Vector2.zero;
            }
            GUI.enabled = true;

            L((_searchPage + 1) + "/" + pages, _hintStyle, GUILayout.Width(40f));
            GUILayout.EndHorizontal();

            if (total == 0)
            {
                L("没有匹配项，换个关键字试试。", _labelStyle);
                return;
            }

            GUILayout.Space(2f);

            // 一页只画 20 行：既省 GUI 开销，也避开 XUnity 之类逐文本处理带来的卡顿
            int start = _searchPage * SearchPageSize;
            int end = Math.Min(start + SearchPageSize, total);

            for (int i = start; i < end; i++)
            {
                var entry = _searchHits[i];
                bool picked = ContainsGuid(_guidText, entry.Guid);

                var text = (picked ? "[已选] " : "") + entry.Guid;
                if (!string.IsNullOrEmpty(entry.File))
                    text += "  <size=10><color=#9aa0a6>" + entry.File + "</color></size>";

                if (B(text, _resultStyle, GUILayout.Height(22f)))
                {
                    PickGuid(entry.Guid);
                    return;
                }
            }
        }

        void PickGuid(string guid)
        {
            var text = _guidText == null ? "" : _guidText.Trim();

            if (text.Length == 0) _guidText = guid;
            else if (!ContainsGuid(text, guid)) _guidText = text + " " + guid;

            _pageWant = 0;
        }

        static bool ContainsGuid(string text, string guid)
        {
            if (string.IsNullOrEmpty(text)) return false;

            var parts = text.Split(new[] { ',', '，', ';', '；', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                if (string.Equals(parts[i], guid, StringComparison.OrdinalIgnoreCase)) return true;
            }

            return false;
        }

        void DrawSettings()
        {
            L("点「改键」后按想要的组合键（Esc 取消），「默认/清除」恢复初始状态。快捷键只在主界面、窗口打开时生效，本页内不响应。", _labelStyle);
            GUILayout.Space(4f);
            L("开关窗口 / payload 重载 出厂就带默认键，其余默认不绑定，都可自行修改。", _labelStyle);
            GUILayout.Space(6f);

            var actions = HotkeyConfig.All;
            for (int i = 0; i < actions.Length; i++)
            {
                var action = actions[i];
                var hk = HotkeyConfig.Get(action);
                bool capturingThis = _capturing && _captureTarget == action;
                var def = HotkeyConfig.Default(action);

                GUILayout.BeginHorizontal();
                L(HotkeyConfig.Name(action), _hintStyle, GUILayout.Width(HotkeyNameW));

                string text;
                if (capturingThis) text = "按下组合键…";
                else if (hk.IsSet) text = hk.Describe();
                else text = "未设置";

                if (!capturingThis && def.IsSet && hk.SameAs(def))
                    text += Lang.T("（默认）");

                L(text, _labelStyle, GUILayout.ExpandWidth(true));

                if (B(capturingThis ? "取消" : "改键", _buttonStyle,
                    GUILayout.Width(Lang.English ? 56f : 50f), GUILayout.Height(22f)))
                {
                    if (capturingThis)
                    {
                        _capturing = false;
                    }
                    else
                    {
                        _capturing = true;
                        _captureTarget = action;
                    }
                }

                if (B(def.IsSet ? "默认" : "清除", _buttonStyle,
                    GUILayout.Width(Lang.English ? 56f : 50f), GUILayout.Height(22f)))
                {
                    HotkeyConfig.Reset(action);
                    if (capturingThis) _capturing = false;
                }

                GUILayout.EndHorizontal();
            }

            GUILayout.Space(10f);
            L("HTTP 接口：给 Python 等外部脚本用，只监听 127.0.0.1，默认关闭。", _labelStyle);
            GUILayout.Space(2f);

            GUILayout.BeginHorizontal();
            L("接口开关", _hintStyle, GUILayout.Width(RowLabelW));

            bool apiOn = GUILayout.Toggle(ApiServer.Enabled, Lang.Gui(Lang.T(" 开启")), _toggleStyle, GUILayout.Height(20f));
            if (apiOn != ApiServer.Enabled) _apiToggle = apiOn ? 1 : 0;

            string apiState;
            if (!ApiServer.Enabled) apiState = Lang.T("已关闭");
            else if (ApiServer.IsRunning) apiState = Lang.F("运行中 · 端口 {0}", ApiServer.Port);
            else apiState = Lang.T("启动失败，端口可能被占用");

            L(apiState, _labelStyle, GUILayout.ExpandWidth(true));
            GUILayout.EndHorizontal();

            GUILayout.Space(8f);
            L("配置写在 BepInEx/hotreload/hotkeys.txt 与 api.txt，删掉即恢复初始状态。", _labelStyle);
        }

        void EnsureStyle()
        {
            if (_font == null)
            {
                try
                {
                    _font = Font.CreateDynamicFontFromOSFont(
                        new[] { "Microsoft YaHei", "SimHei", "Meiryo", "Arial Unicode MS", "Arial" }, 13);
                }
                catch (Exception)
                {
                    _font = null;
                }
            }

            if (_windowStyle != null) return;

            var line = new Color(0.32f, 0.32f, 0.35f, 1f);

            _texWindow = MakeBox(new Color(0.14f, 0.14f, 0.15f, 0.98f), line);
            _texBox = MakeBox(new Color(0.06f, 0.06f, 0.07f, 1f), line);
            _texButton = MakeBox(new Color(0.21f, 0.21f, 0.23f, 1f), line);
            _texButtonHover = MakeBox(new Color(0.29f, 0.29f, 0.32f, 1f), line);
            _texButtonActive = MakeBox(new Color(0.37f, 0.37f, 0.41f, 1f), line);
            _texField = MakeBox(new Color(0.06f, 0.06f, 0.07f, 1f), line);

            _windowStyle = new GUIStyle(GUI.skin.box);
            _windowStyle.normal.background = _texWindow;
            _windowStyle.border = new RectOffset(1, 1, 1, 1);
            _windowStyle.padding = new RectOffset(0, 0, 0, 0);
            _windowStyle.margin = new RectOffset(0, 0, 0, 0);

            // 标题栏底色
            var titleBg = MakeBox(new Color(0.19f, 0.19f, 0.21f, 1f), line);
            _titleStyle = new GUIStyle(GUI.skin.label);
            _titleStyle.normal.background = titleBg;
            _titleStyle.normal.textColor = new Color(0.92f, 0.92f, 0.94f, 1f);
            _titleStyle.alignment = TextAnchor.MiddleCenter;
            _titleStyle.fontStyle = FontStyle.Bold;
            _titleStyle.richText = true;
            _titleStyle.border = new RectOffset(1, 1, 1, 1);

            _labelStyle = new GUIStyle(GUI.skin.label);
            _labelStyle.normal.textColor = new Color(0.82f, 0.82f, 0.85f, 1f);
            _labelStyle.wordWrap = true;
            _labelStyle.fontSize = 12;

            _hintStyle = new GUIStyle(GUI.skin.label);
            _hintStyle.normal.textColor = new Color(0.70f, 0.70f, 0.74f, 1f);
            _hintStyle.alignment = TextAnchor.MiddleLeft;
            _hintStyle.margin = new RectOffset(0, 0, 0, 0);

            _boxStyle = new GUIStyle(GUI.skin.box);
            _boxStyle.normal.background = _texBox;
            _boxStyle.border = new RectOffset(1, 1, 1, 1);
            _boxStyle.padding = new RectOffset(6, 6, 6, 6);
            _boxStyle.margin = new RectOffset(0, 0, 0, 0);

            _smallStyle = new GUIStyle(GUI.skin.button);
            _smallStyle.normal.background = _texButton;
            _smallStyle.hover.background = _texButtonHover;
            _smallStyle.active.background = _texButtonActive;
            _smallStyle.normal.textColor = new Color(0.88f, 0.88f, 0.90f, 1f);
            _smallStyle.hover.textColor = Color.white;
            _smallStyle.active.textColor = Color.white;
            _smallStyle.alignment = TextAnchor.MiddleCenter;
            _smallStyle.fontSize = 12;
            _smallStyle.padding = new RectOffset(0, 0, 0, 0);
            _smallStyle.border = new RectOffset(1, 1, 1, 1);
            _smallStyle.margin = new RectOffset(0, 0, 0, 0);

            _buttonStyle = new GUIStyle(GUI.skin.button);
            _buttonStyle.normal.background = _texButton;
            _buttonStyle.hover.background = _texButtonHover;
            _buttonStyle.active.background = _texButtonActive;
            _buttonStyle.normal.textColor = new Color(0.88f, 0.88f, 0.90f, 1f);
            _buttonStyle.hover.textColor = Color.white;
            _buttonStyle.active.textColor = Color.white;
            _buttonStyle.alignment = TextAnchor.MiddleCenter;
            _buttonStyle.fontSize = 12;
            _buttonStyle.padding = new RectOffset(4, 4, 2, 2);
            _buttonStyle.margin = new RectOffset(1, 1, 0, 0);
            _buttonStyle.border = new RectOffset(1, 1, 1, 1);

            // guid 搜索结果行：左对齐 + 富文本（guid 后面跟灰色文件名）
            _resultStyle = new GUIStyle(GUI.skin.button);
            _resultStyle.normal.background = _texButton;
            _resultStyle.hover.background = _texButtonHover;
            _resultStyle.active.background = _texButtonActive;
            _resultStyle.normal.textColor = new Color(0.90f, 0.91f, 0.93f, 1f);
            _resultStyle.hover.textColor = Color.white;
            _resultStyle.active.textColor = Color.white;
            _resultStyle.alignment = TextAnchor.MiddleLeft;
            _resultStyle.richText = true;
            _resultStyle.fontSize = 12;
            _resultStyle.padding = new RectOffset(8, 8, 0, 0);
            _resultStyle.border = new RectOffset(1, 1, 1, 1);

            _fieldStyle = new GUIStyle(GUI.skin.textField);
            _fieldStyle.normal.background = _texField;
            _fieldStyle.focused.background = _texField;
            _fieldStyle.normal.textColor = new Color(0.90f, 0.90f, 0.92f, 1f);
            _fieldStyle.focused.textColor = Color.white;
            _fieldStyle.padding = new RectOffset(6, 6, 4, 4);
            _fieldStyle.border = new RectOffset(1, 1, 1, 1);

            _toggleStyle = new GUIStyle(GUI.skin.toggle);
            _toggleStyle.normal.textColor = new Color(0.82f, 0.82f, 0.85f, 1f);
            _toggleStyle.onNormal.textColor = new Color(0.90f, 0.90f, 0.92f, 1f);
            _toggleStyle.hover.textColor = Color.white;
            _toggleStyle.onHover.textColor = Color.white;
            _toggleStyle.fontSize = 12;
        }

        static Texture2D MakeBox(Color fill, Color border)
        {
            var t = new Texture2D(3, 3, TextureFormat.RGBA32, false);
            for (int y = 0; y < 3; y++)
            {
                for (int x = 0; x < 3; x++)
                    t.SetPixel(x, y, (x == 0 || y == 0 || x == 2 || y == 2) ? border : fill);
            }
            t.filterMode = FilterMode.Point;
            t.wrapMode = TextureWrapMode.Clamp;
            t.Apply();
            return t;
        }
    }
}
