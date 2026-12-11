using System.Text;
using TMPro;
using UnityEngine;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// A control-room CRT that is alive: green code rains down it, and every few seconds the picture tears,
    /// jumps and flashes a red error before settling again. The canvas and text exist in the scene; this only
    /// rewrites the text. It stops updating when the player is far away (Quest budget).
    /// </summary>
    public class MatrixScreen : MonoBehaviour
    {
        [SerializeField] private TMP_Text text;
        [SerializeField] private RectTransform shake;
        [SerializeField] private int columns = 22;
        [SerializeField] private int rows = 10;
        [SerializeField] private float stepSeconds = 0.08f;
        [SerializeField] private float activeDistance = 14f;
        [SerializeField] private Vector2 glitchEvery = new Vector2(2.5f, 7f);
        [SerializeField] private string[] glitchLines = { "SYSTEM FAILURE", "ERR 0x0DEAD", "NO SIGNAL", "HE IS HERE", "DON'T TURN AROUND", "CORE TEMP CRITICAL" };

        private const string Glyphs = "0123456789ABCDEFXZQ#$%&*+=?/|{}[]";
        private char[,] _cells;
        private float[] _head;
        private float[] _speed;
        private float _next, _nextGlitch, _glitchUntil;
        private Vector2 _home;
        private readonly StringBuilder _sb = new StringBuilder(1024);

        private void Awake()
        {
            _cells = new char[rows, columns];
            _head = new float[columns];
            _speed = new float[columns];
            for (int c = 0; c < columns; c++) { _head[c] = Random.Range(-rows, rows); _speed[c] = Random.Range(0.5f, 1.4f); }
            for (int r = 0; r < rows; r++) for (int c = 0; c < columns; c++) _cells[r, c] = Glyph();
            if (shake != null) _home = shake.anchoredPosition;
            _nextGlitch = Time.time + Random.Range(glitchEvery.x, glitchEvery.y);
        }

        private char Glyph() { return Glyphs[Random.Range(0, Glyphs.Length)]; }

        private void Update()
        {
            if (text == null || Time.time < _next) return;
            _next = Time.time + stepSeconds;
            PlayerRig rig = PlayerRig.Instance;
            if (rig != null && rig.Head != null && (rig.Head.position - transform.position).sqrMagnitude > activeDistance * activeDistance) return;

            if (Time.time >= _nextGlitch)
            {
                _glitchUntil = Time.time + Random.Range(0.12f, 0.35f);
                _nextGlitch = Time.time + Random.Range(glitchEvery.x, glitchEvery.y);
            }
            if (Time.time < _glitchUntil) { Glitch(); return; }
            if (shake != null) shake.anchoredPosition = _home;
            Rain();
        }

        private void Rain()
        {
            for (int c = 0; c < columns; c++)
            {
                _head[c] += _speed[c];
                if (_head[c] > rows + 8) { _head[c] = Random.Range(-6f, 0f); _speed[c] = Random.Range(0.5f, 1.4f); }
                if (Random.value < 0.25f) _cells[Random.Range(0, rows), c] = Glyph();
            }
            _sb.Length = 0;
            _sb.Append("<mspace=0.6em>");
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < columns; c++)
                {
                    float d = _head[c] - r;
                    if (d < 0f || d > 7f) _sb.Append(' ');
                    else if (d < 1f) _sb.Append("<color=#E8FFE8>").Append(_cells[r, c]).Append("</color>");
                    else if (d < 3.5f) _sb.Append("<color=#3BFF6A>").Append(_cells[r, c]).Append("</color>");
                    else _sb.Append("<color=#0E7A2A>").Append(_cells[r, c]).Append("</color>");
                }
                if (r < rows - 1) _sb.Append('\n');
            }
            text.text = _sb.ToString();
        }

        private void Glitch()
        {
            if (shake != null) shake.anchoredPosition = _home + new Vector2(Random.Range(-18f, 18f), Random.Range(-6f, 6f));
            _sb.Length = 0;
            _sb.Append("<mspace=0.6em>");
            string line = glitchLines[Random.Range(0, glitchLines.Length)];
            int at = Random.Range(2, rows - 2);
            for (int r = 0; r < rows; r++)
            {
                if (r == at) { _sb.Append("<color=#FF2A1F><b>").Append(line).Append("</b></color>"); }
                else
                {
                    _sb.Append("<color=#").Append(Random.value < 0.5f ? "FF2A1F" : "1F3B26").Append('>');
                    int n = Random.Range(0, columns);
                    for (int c = 0; c < n; c++) _sb.Append(Random.value < 0.3f ? '#' : Glyph());
                    _sb.Append("</color>");
                }
                if (r < rows - 1) _sb.Append('\n');
            }
            text.text = _sb.ToString();
        }

#if UNITY_EDITOR
        public void EditorConfigure(TMP_Text t, RectTransform s) { text = t; shake = s; }
#endif
    }
}
