using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BloodRain.Core.Data;
using BloodRain.Presentation;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace BloodRain.Editor
{
    // 데이터 JSON 보기 창(DV-01U, 기획서 15장 '계층 구조' 아래). 보기만 한다 — 원본은 Resources/Data/*.json 이고,
    // 고치면 테스트가 기획서 표와 대조하니 여기서는 손대지 않는다.
    // 왼쪽: GameData.FileNames. 오른쪽: 그 파일의 '목록'(id 가 든 객체 배열)마다 표 하나(id·이름·숫자 칸)와 맨 위 낱값.
    // 이름 칸은 Core Strings 키 규칙(StringCatalog)대로 키를 만들어 고른 언어로 보여 준다. PlayerPrefs 언어(Loc.Lang)는 건드리지 않는다.
    public sealed class DataViewer : EditorWindow
    {
        const int MaxColumns = 14;
        const int MaxDepth = 4;
        const float ColWidth = 92f, IdWidth = 170f, NameWidth = 150f;

        [MenuItem("BloodRain/데이터 보기")]
        static void Open() => GetWindow<DataViewer>("데이터 보기").Show();

        sealed class Table
        {
            public string Path = "";      // 화면에 보이는 경로(enemies.bosses)
            public string KeyPrefix = ""; // 문구 키 앞부분(Strings 규칙)
            public List<JObject> Rows = new List<JObject>();
            public List<string> Columns = new List<string>();
            public bool Open = true;
        }

        string _file = "weapons";
        string _lang = "ko";
        Vector2 _leftScroll, _rightScroll;
        string _error;
        readonly List<Table> _tables = new List<Table>();
        readonly List<KeyValuePair<string, string>> _scalars = new List<KeyValuePair<string, string>>();
        Dictionary<string, string> _files;
        StringCatalog _catalog;
        Strings _strings;
        int _gameDataCount = -1;

        void OnEnable() => Reload();

        void Reload()
        {
            _error = null;
            _files = new Dictionary<string, string>();
            foreach (var name in GameData.FileNames)
            {
                var asset = Resources.Load<TextAsset>($"{DataBoot.ResourceDir}/{name}");
                if (asset != null) _files[name] = asset.text;
            }
            try
            {
                // 게임과 같은 길(FromJson)로 한 번 읽어 깨진 파일이 없는지 본다.
                var data = GameData.FromJson(_files);
                _gameDataCount = data.Weapons.Count + data.Passives.Count + data.Enemies.Count;
                var ko = Resources.Load<TextAsset>($"{DataBoot.ResourceDir}/strings/{StringCatalog.KoreanFile}");
                _catalog = StringCatalog.FromData(_files, ko != null ? ko.text : "{}");
            }
            catch (Exception e)
            {
                _error = e.Message;
                _catalog = null;
            }
            LoadStrings();
            Select(_file);
        }

        void LoadStrings()
        {
            _strings = null;
            if (_catalog == null) return;
            var asset = _lang == "ko" ? null : Resources.Load<TextAsset>($"{DataBoot.ResourceDir}/strings/{_lang}");
            _strings = Strings.Load(_lang, _catalog, asset != null ? asset.text : null);
        }

        void Select(string file)
        {
            _file = file;
            _tables.Clear();
            _scalars.Clear();
            if (_files == null || !_files.TryGetValue(file, out var text)) return;
            JToken root;
            try { root = JToken.Parse(text); }
            catch (Exception e) { _error = $"{file}.json: {e.Message}"; return; }
            Collect(root, file, file, file, top: true, depth: 0);
            _rightScroll = Vector2.zero;
        }

        // StringCatalog.Walk 와 같은 규칙으로 경로를 만든다: 맨 앞 칸이 파일 이름과 같은 배열이면 한 번만, 끝의 Ko 는 뗌, '_' 칸은 건너뜀.
        void Collect(JToken token, string file, string shown, string key, bool top, int depth)
        {
            if (depth > MaxDepth) return;
            if (token is JArray arr)
            {
                var rows = arr.OfType<JObject>().ToList();
                if (rows.Count > 0 && rows.Count == arr.Count && rows.Any(r => r["id"] != null))
                {
                    _tables.Add(new Table { Path = shown, KeyPrefix = key, Rows = rows, Columns = ColumnsOf(rows) });
                    return;
                }
                return;
            }
            if (!(token is JObject obj)) return;
            foreach (var p in obj.Properties())
            {
                if (p.Name.StartsWith("_", StringComparison.Ordinal)) continue;
                bool skip = top && p.Name == file && p.Value is JArray;
                string field = FieldName(p.Name);
                string nextKey = skip ? key : key + "." + field;
                string nextShown = skip ? shown : shown + "." + p.Name;
                if (p.Value is JValue v)
                {
                    if (depth <= 1) _scalars.Add(new KeyValuePair<string, string>(nextShown.Substring(file.Length + 1), Show(v)));
                    continue;
                }
                Collect(p.Value, file, nextShown, nextKey, false, depth + 1);
            }
        }

        static string FieldName(string name) =>
            name.Length > 2 && name.EndsWith("Ko", StringComparison.Ordinal) ? name.Substring(0, name.Length - 2) : name;

        // 숫자 칸을 먼저, 그다음 짧은 글·참거짓. id·nameKo 는 따로 그린다.
        static List<string> ColumnsOf(List<JObject> rows)
        {
            var numeric = new List<string>();
            var other = new List<string>();
            foreach (var r in rows)
                foreach (var p in r.Properties())
                {
                    if (p.Name == "id" || p.Name == "nameKo" || p.Name.StartsWith("_", StringComparison.Ordinal)) continue;
                    if (!(p.Value is JValue v)) continue;
                    bool isNum = v.Type == JTokenType.Integer || v.Type == JTokenType.Float;
                    var list = isNum ? numeric : other;
                    if (!numeric.Contains(p.Name) && !other.Contains(p.Name)) list.Add(p.Name);
                }
            return numeric.Concat(other).Take(MaxColumns).ToList();
        }

        static string Show(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null) return "";
            if (t is JValue v)
            {
                switch (v.Type)
                {
                    case JTokenType.Float: return Convert.ToDouble(v.Value, CultureInfo.InvariantCulture).ToString("0.###", CultureInfo.InvariantCulture);
                    case JTokenType.Integer: return Convert.ToInt64(v.Value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
                    case JTokenType.Boolean: return (bool)v ? "참" : "거짓";
                    default:
                        var s = v.ToString(CultureInfo.InvariantCulture);
                        return s.Length > 28 ? s.Substring(0, 27) + "…" : s;
                }
            }
            return t.Type == JTokenType.Array ? $"[{((JArray)t).Count}]" : "{…}";
        }

        string NameOf(Table t, JObject row)
        {
            var id = row["id"];
            var ko = row["nameKo"];
            if (ko == null) return "";
            var korean = (string)ko;
            if (_strings == null || id == null || id.Type != JTokenType.String) return korean;
            return _strings.Get($"{t.KeyPrefix}.{(string)id}.name", korean);
        }

        void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("다시 읽기", EditorStyles.toolbarButton, GUILayout.Width(70))) Reload();
                GUILayout.Label("언어", GUILayout.Width(30));
                int li = Array.IndexOf(Strings.Languages, _lang);
                int ni = EditorGUILayout.Popup(Mathf.Max(0, li), Strings.Languages, EditorStyles.toolbarPopup, GUILayout.Width(80));
                if (ni != li && ni >= 0) { _lang = Strings.Languages[ni]; LoadStrings(); }
                GUILayout.FlexibleSpace();
                GUILayout.Label(_gameDataCount >= 0 ? $"GameData 읽힘(무공·심법·적 {_gameDataCount})" : "GameData 못 읽음", EditorStyles.miniLabel);
            }
            if (!string.IsNullOrEmpty(_error)) EditorGUILayout.HelpBox(_error, MessageType.Error);

            using (new EditorGUILayout.HorizontalScope())
            {
                using (var s = new EditorGUILayout.ScrollViewScope(_leftScroll, GUILayout.Width(130)))
                {
                    _leftScroll = s.scrollPosition;
                    foreach (var name in GameData.FileNames)
                    {
                        var style = name == _file ? EditorStyles.boldLabel : EditorStyles.label;
                        if (GUILayout.Button(name, style)) Select(name);
                    }
                }
                using (var s = new EditorGUILayout.ScrollViewScope(_rightScroll))
                {
                    _rightScroll = s.scrollPosition;
                    DrawFile();
                }
            }
        }

        void DrawFile()
        {
            GUILayout.Label($"{_file}.json — 목록 {_tables.Count}개, 낱값 {_scalars.Count}개 (보기만, 고치기는 JSON 에서)", EditorStyles.boldLabel);
            if (_scalars.Count > 0)
            {
                foreach (var kv in _scalars)
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label(kv.Key, GUILayout.Width(260));
                        GUILayout.Label(kv.Value);
                    }
                GUILayout.Space(6);
            }
            foreach (var t in _tables)
            {
                t.Open = EditorGUILayout.Foldout(t.Open, $"{t.Path} ({t.Rows.Count})", true);
                if (!t.Open) continue;
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("id", EditorStyles.miniBoldLabel, GUILayout.Width(IdWidth));
                    GUILayout.Label("이름", EditorStyles.miniBoldLabel, GUILayout.Width(NameWidth));
                    foreach (var c in t.Columns) GUILayout.Label(c, EditorStyles.miniBoldLabel, GUILayout.Width(ColWidth));
                }
                foreach (var row in t.Rows)
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label(Show(row["id"]), GUILayout.Width(IdWidth));
                        GUILayout.Label(NameOf(t, row), GUILayout.Width(NameWidth));
                        foreach (var c in t.Columns) GUILayout.Label(Show(row[c]), GUILayout.Width(ColWidth));
                    }
                GUILayout.Space(8);
            }
        }
    }
}
