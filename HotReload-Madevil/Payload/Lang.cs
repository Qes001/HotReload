// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;

namespace HotReload.Payload
{
    /// <summary>
    /// 界面语言：默认中文，标题栏左上角按钮在 中文 / English 之间切换。
    /// 选择存 BepInEx/hotreload/lang.txt（en / zh），payload 重载后保持。
    /// </summary>
    internal static class Lang
    {
        static bool _loaded;
        static bool _english;
        static int[] _logOrder;

        public static bool English { get { EnsureLoaded(); return _english; } }

        /// <summary>按钮显示当前语言，点一下切到另一种。</summary>
        public static string ButtonText { get { return "\u180E" + (English ? "EN" : "中"); } }

        // XUnity.AutoTranslator 配了 FromLanguage=en / zh-CN，会把英文按钮再翻回中文。
        // 它的 IgnoreTextStartingWith 默认含 \u180e，开头带这个零宽字符的文本会被跳过。
        const string SkipAutoTranslator = "\u180E";

        /// <summary>所有交给 IMGUI 显示的文本都加前缀，避免被自动翻译二次改写。</summary>
        public static string Gui(string text)
        {
            return SkipAutoTranslator + (text ?? "");
        }

        static string ConfigPath
        {
            get
            {
                try { return Path.Combine(Path.Combine(BepInEx.Paths.BepInExRootPath, "hotreload"), "lang.txt"); }
                catch (Exception) { return null; }
            }
        }

        static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;

            try
            {
                var path = ConfigPath;
                if (path != null && File.Exists(path))
                {
                    var value = File.ReadAllText(path).Trim();
                    _english = value.Equals("en", StringComparison.OrdinalIgnoreCase)
                        || value.Equals("english", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch (Exception) { }

            if (_logOrder == null)
            {
                _logOrder = new int[LogZh.Length];
                for (int i = 0; i < _logOrder.Length; i++) _logOrder[i] = i;
                Array.Sort(_logOrder, delegate(int a, int b) { return LogZh[b].Length - LogZh[a].Length; });
            }
        }

        public static void Toggle()
        {
            Set(!English);
        }

        public static void Set(bool english)
        {
            _english = english;
            _loaded = true;

            try
            {
                var path = ConfigPath;
                if (path == null) return;
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, english ? "en" : "zh");
            }
            catch (Exception) { }
        }

        /// <summary>界面文案的整句翻译，没登记的原文返回。</summary>
        public static string T(string zh)
        {
            if (!English) return zh;
            for (int i = 0; i < UiZh.Length; i++)
                if (string.Equals(UiZh[i], zh, StringComparison.Ordinal)) return UiEn[i];
            if (zh != null && zh.StartsWith("小键盘", StringComparison.Ordinal))
                return "Keypad " + zh.Substring(3);
            return zh;
        }

        /// <summary>带占位符的文案（中文模板仍写在调用处，便于对照）。</summary>
        public static string F(string zh, params object[] args)
        {
            var text = T(zh);
            return args == null || args.Length == 0 ? text : string.Format(text, args);
        }

        /// <summary>
        /// 日志按片段翻译：很多日志由 zipmod 名、数量等拼出来，整句匹配不上。
        /// 长的片段先替换，避免「失败」这种短词先把「失败[缓存 ...]」拆开。
        /// </summary>
        public static string Log(string line)
        {
            if (!English || string.IsNullOrEmpty(line)) return line;
            EnsureLoaded();

            var text = line;
            for (int i = 0; i < _logOrder.Length; i++)
            {
                int k = _logOrder[i];
                text = text.Replace(LogZh[k], LogEn[k]);
            }
            return text;
        }

        static readonly string[] UiZh =
        {
            "HotReload  热重载  <size=10><color=#9aa0a6>v1.5.0 by Qes001</color></size>",
            "界面异常: ",
            "内容包",
            "搜",
            "选项",
            " 表格/manifest",
            "操作",
            "返回",
            "释放",
            "重载",
            "检索",
            "清空",
            "导出",
            "设置",
            "输入 guid 或 zipmod 文件名的一部分，点「搜索」列出匹配项，点结果就直接填进「内容包」。",
            "关键字",
            "搜索",
            "刷新",
            "还没有 guid 索引：Sideloader 就绪后点「刷新」；或者回主界面点一次「检索」。",
            "共 {0} 个包。输入关键字后点「搜索」（留空会列出全部）。",
            "共 {0} 个包，匹配 {1}",
            "（只列前 {0} 条，多打几个字缩小范围）",
            "上一页",
            "下一页",
            "没有匹配项，换个关键字试试。",
            "[已选] ",
            "guid 索引较慢: {0} 个 / {1} ms",
            "点「改键」后按想要的组合键（Esc 取消），「默认/清除」恢复初始状态。快捷键只在主界面、窗口打开时生效，本页内不响应。",
            "开关窗口 / payload 重载 出厂就带默认键，其余默认不绑定，都可自行修改。",
            "按下组合键…",
            "取消",
            "改键",
            "默认",
            "清除",
            "（默认）",
            "未设置",
            "开关窗口",
            "payload 重载",
            "清空日志",
            "导出日志",
            "HTTP 接口：给 Python 等外部脚本用，只监听 127.0.0.1，默认关闭。",
            "接口开关",
            " 开启",
            "已关闭",
            "运行中 · 端口 {0}",
            "启动失败，端口可能被占用",
            "配置写在 BepInEx/hotreload/hotkeys.txt 与 api.txt，删掉即恢复初始状态。"
        };

        static readonly string[] UiEn =
        {
            "HotReload  Zipmod Hot Reload  <size=10><color=#9aa0a6>v1.5.0 by Qes001</color></size>",
            "UI error: ",
            "Content pack",
            "Find",
            "Options",
            " Lists/manifest",
            "Actions",
            "Back",
            "Release",
            "Reload",
            "Rescan",
            "Clear",
            "Export",
            "Settings",
            "Enter part of a guid or zipmod filename, click \"Search\" to list matches, then click a result to fill \"Content pack\".",
            "Keyword",
            "Search",
            "Refresh",
            "No guid index yet: click \"Refresh\" once Sideloader is ready, or go back and click \"Rescan\".",
            "{0} pack(s) indexed. Enter a keyword and click \"Search\" (leave empty to list all).",
            "{0} pack(s), {1} match(es)",
            " (first {0} shown; try a narrower keyword)",
            "Prev",
            "Next",
            "No matches. Try another keyword.",
            "[selected] ",
            "guid index is slow: {0} / {1} ms",
            "Click \"Bind\", then press a key combination (Esc cancels). \"Default\"/\"Clear\" restores the initial state. Hotkeys work only on the main page while the window is open.",
            "Toggle window / payload reload have default keys; the rest are unbound by default. All can be changed.",
            "Press keys...",
            "Cancel",
            "Bind",
            "Default",
            "Clear",
            " (default)",
            "Unbound",
            "Toggle window",
            "Reload payload",
            "Clear log",
            "Export log",
            "HTTP API: for Python and other external scripts, listens on 127.0.0.1 only, off by default.",
            "API server",
            " Enabled",
            "Off",
            "Running · port {0}",
            "Failed to start (port may be in use)",
            "Settings are saved in BepInEx/hotreload/hotkeys.txt and api.txt; delete them to reset."
        };

        static readonly string[] LogZh =
        {
            "Sideloader 桥接不可用",
            "桥接不可用",
            "就绪（",
            "）· build ",
            "。Ctrl+F7 开关窗口；填 guid -> 释放 -> 覆盖 unity3d -> 重载",
            "日志已导出: ",
            "导出失败: ",
            "请先输入 guid",
            "开始释放 ",
            " 个 guid...",
            " : 找不到对应的 zipmod（guid 写错了？）",
            " : 文件不存在 ",
            " 已释放（",
            "）文件",
            "仍被占用！",
            "仍被占用",
            "可以覆盖",
            " 不在 Sideloader 打开列表里，但文件仍被占用（",
            " 没有打开的句柄（",
            "），可以直接覆盖",
            "没有可操作的文件",
            "释放完成，可以覆盖了",
            "没有已释放的包，先点“释放”",
            "开始重载 ",
            " 个包（",
            "unity3d + 表格/manifest",
            "仅 unity3d，表格/manifest 未勾选：csv/xml 的改动不会生效",
            " 文件不存在",
            " 重载抛异常: ",
            " 已被重新打开（占用中，下次覆盖前要先释放）",
            " 当前未占用",
            "没有包重载成功",
            "重载完成：已刷新 ",
            " 个角色的衣服/饰品/头发",
            "重载完成：当前场景没有角色，进场景或重读卡片后生效",
            "表格/manifest 已重读并强刷界面；某个分类若还显示旧项，切一次分类即可",
            "重载失败: ",
            "开始检索新增 zipmod（新包会连表格一起注册）...",
            "已加入 ",
            " 个新包，切一次分类就能看到新内容",
            "检索失败: ",
            "刷新角色失败: ",
            "MaterialEditor 恢复失败: ",
            "找不到 Manager.Character",
            "拿不到 Manager.Character 实例",
            "Manager.Character 上没有 chaListCtrl",
            "chaListCtrl 为 null",
            "获取 ChaListControl 失败: ",
            "没找到 zipmod 目录（Sideloader.ModsDirectory 读不到）",
            "没有发现新的 zipmod（扫了 ",
            " 个目录",
            " 个包不在基线里，疑似扫描记录丢失：重启一次游戏（启动时会重建基线）再检索",
            "，跳过同 guid 旧版本 ",
            "Sideloader.Archives 读取失败",
            "打开 zip 失败: ",
            "zip 类型不匹配: ",
            "失败[缓存 ",
            "]，kept previous state",
            "bundle 共",
            " 缓存=",
            " 摘旧加载器=",
            " 卸载旧缓存=",
            " 注册=缓存",
            " 首个注册错误: ",
            " 卸载异常: ",
            "（Sideloader 装载）",
            "Sideloader 装载失败: ",
            "委托创建失败 (",
            " 注册=",
            " 失败=",
            " 首个错误: ",
            "失败: ",
            "失败[",
            "清旧句柄异常(",
            "清旧句柄=",
            " 外部表=",
            "外部表=",
            " 样本=",
            "bundle: Bundles 字段读取失败",
            "bundle 枚举失败: ",
            "bundle: zip 里没有 .unity3d",
            "manifest 跳过（接口缺失）",
            "manifest 没读到",
            "manifest 没有 guid",
            "manifest 刷新失败: ",
            "new ZipFile 失败: ",
            "csv 跳过（没拿到 ChaListControl）",
            "类目",
            " 入列=",
            "bundle 缓存清理：删除 ",
            "bundle 缓存 ",
            " 个，释放 ",
            "，当前 ",
            "MB（上限 ",
            " 个新包",
            "已解锁",
            "缺",
            "HTTP 接口未开启（窗口 →「设置」里可以打开）",
            "HTTP 接口已关闭",
            "API 已启动: ",
            "（需要 token）",
            "（仅本机可访问）",
            " · GET /status 看接口列表",
            "API 启动失败: ",
            "日志已清空"
        };

        static readonly string[] LogEn =
        {
            "Sideloader bridge unavailable",
            "bridge unavailable",
            "Ready (",
            ") · build ",
            ". Ctrl+F7 toggles the window; enter guid -> Release -> overwrite unity3d -> Reload",
            "Log exported: ",
            "Export failed: ",
            "Enter a guid first",
            "Releasing ",
            " guid(s)...",
            " : no matching zipmod (wrong guid?)",
            " : file missing ",
            " released (",
            ") file",
            "still locked!",
            "still locked",
            "ready to overwrite",
            " is not in Sideloader's open list, but the file is still locked (",
            " has no open handle (",
            "), ready to overwrite",
            "No files to work on",
            "Release done; ready to overwrite",
            "No released packages; click \"Release\" first",
            "Reloading ",
            " package(s) (",
            "unity3d + lists/manifest",
            "unity3d only; lists/manifest unchecked: csv/xml changes won't apply",
            " file missing",
            " reload threw: ",
            " reopened (locked; release before overwriting)",
            " currently unlocked",
            "No package reloaded successfully",
            "Reload done: refreshed ",
            " character(s): clothes/accessories/hair",
            "Reload done: no characters in the current scene; enter a scene or reload a card to apply",
            "Lists/manifest reloaded and UI refreshed; switch a category once if old items remain",
            "Reload failed: ",
            "Scanning for new zipmods (new packs are registered with their lists)...",
            "Added ",
            " new pack(s); switch a category once to see them",
            "Rescan failed: ",
            "Character refresh failed: ",
            "MaterialEditor restore failed: ",
            "Manager.Character not found",
            "Could not get Manager.Character instance",
            "Manager.Character has no chaListCtrl",
            "chaListCtrl is null",
            "Failed to get ChaListControl: ",
            "No zipmod directory found (cannot read Sideloader.ModsDirectory)",
            "No new zipmods found (scanned ",
            " directories",
            " packs not in baseline; scan records seem lost. Restart the game and rescan",
            ", skipped old versions with the same guid: ",
            "Failed to read Sideloader.Archives",
            "Failed to open zip: ",
            "Unexpected zip type: ",
            "Failed[cache ",
            "], kept previous state",
            "bundle total ",
            " cached=",
            " detached loaders=",
            " unloaded old cache=",
            " registered=cache",
            " first register error: ",
            " unload error: ",
            " (loaded by Sideloader)",
            "Sideloader load failed: ",
            "delegate creation failed (",
            " registered=",
            " failed=",
            " first error: ",
            "Failed: ",
            "Failed[",
            "clear-handle error(",
            "cleared old handles=",
            " external lists=",
            "external lists=",
            " sample=",
            "bundle: failed to read Bundles field",
            "bundle enumeration failed: ",
            "bundle: no .unity3d in zip",
            "manifest skipped (API missing)",
            "manifest not read",
            "manifest has no guid",
            "manifest refresh failed: ",
            "new ZipFile failed: ",
            "csv skipped (no ChaListControl)",
            "category",
            " listed=",
            "bundle cache cleanup: deleted ",
            "bundle cache ",
            ", freed ",
            ", now ",
            "MB (limit ",
            " new packs",
            "unlocked",
            "missing",
            "HTTP API is off (turn it on in Settings)",
            "HTTP API closed",
            "API started: ",
            " (token required)",
            " (local machine only)",
            " · GET /status lists endpoints",
            "API start failed: ",
            "Log cleared"
        };
    }
}
