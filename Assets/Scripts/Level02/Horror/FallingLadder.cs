using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Climbing;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// Section 4 climb room: the rusty ladder shines (it looks like the way up). The moment the player climbs
    /// it, its bolts snap: the hands are torn off the rungs and the ladder topples into the water with a crash.
    /// Then the bricks/holds in the wall start shining instead - the player has to climb the wall.
    /// </summary>
    public class FallingLadder : MonoBehaviour, ISectionResettable
    {
        [SerializeField] private Transform ladder;
        [SerializeField] private ClimbInteractable[] rungs;
        [SerializeField] private Renderer[] ladderRenderers;
        [SerializeField] private Renderer[] brickRenderers;
        [SerializeField] private Light ladderGlow;
        [SerializeField] private Light brickGlow;
        [SerializeField] private Vector3 awayFromWall = Vector3.forward;
        [SerializeField] private float fallAngle = 78f;
        [SerializeField] private float holdBeforeFall = 0.9f;
        [SerializeField] private Color ladderGlowColor = new Color(1f, 0.75f, 0.3f);
        [SerializeField] private Color brickGlowColor = new Color(1f, 0.85f, 0.15f);
        [SerializeField] private string fallToast = "The ladder broke away! Climb the SHINING bricks in the wall.";

        public SectionId Section => SectionId.DamagedTunnel;

        private Vector3 _pos;
        private Quaternion _rot;
        private bool _fallen, _falling;
        private readonly List<Material> _ladderMats = new List<Material>();
        private readonly List<Material> _brickMats = new List<Material>();
        private readonly List<Color> _brickBase = new List<Color>();
        private static readonly int Emission = Shader.PropertyToID("_EmissionColor");

        private void Awake()
        {
            if (ladder == null) ladder = transform;
            _pos = ladder.position;
            _rot = ladder.rotation;
            Collect(ladderRenderers, _ladderMats, null);
            Collect(brickRenderers, _brickMats, _brickBase);
            if (brickGlow != null) brickGlow.enabled = false;
        }

        private static void Collect(Renderer[] rs, List<Material> into, List<Color> baseCols)
        {
            if (rs == null) return;
            for (int i = 0; i < rs.Length; i++)
            {
                if (rs[i] == null) continue;
                Material[] ms = rs[i].materials;   // instances: only these few renderers glow
                for (int k = 0; k < ms.Length; k++)
                {
                    ms[k].EnableKeyword("_EMISSION");
                    ms[k].globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    into.Add(ms[k]);
                    if (baseCols != null) baseCols.Add(ms[k].HasProperty(Emission) ? ms[k].GetColor(Emission) : Color.black);
                }
            }
        }

        private void OnEnable()
        {
            if (rungs == null) return;
            for (int i = 0; i < rungs.Length; i++) if (rungs[i] != null) rungs[i].selectEntered.AddListener(OnGrab);
        }

        private void OnDisable()
        {
            if (rungs == null) return;
            for (int i = 0; i < rungs.Length; i++) if (rungs[i] != null) rungs[i].selectEntered.RemoveListener(OnGrab);
        }

        private void Update()
        {
            ConfinedDirector d = ConfinedDirector.Current;
            bool here = d != null && d.CurrentSection == SectionId.DamagedTunnel;
            float pulse = 0.55f + 0.45f * Mathf.Sin(Time.time * 3.2f);
            if (!_fallen)
            {
                for (int i = 0; i < _ladderMats.Count; i++) _ladderMats[i].SetColor(Emission, ladderGlowColor * (here ? pulse * 0.9f : 0f));
                if (ladderGlow != null) ladderGlow.intensity = here ? 0.6f + pulse * 0.9f : 0f;
            }
            else
            {
                for (int i = 0; i < _brickMats.Count; i++) _brickMats[i].SetColor(Emission, _brickBase[i] + brickGlowColor * (pulse * 1.6f));
                if (brickGlow != null) brickGlow.intensity = 0.8f + pulse * 1.2f;
            }
        }

        private void OnGrab(SelectEnterEventArgs args)
        {
            if (_fallen || _falling) return;
            StartCoroutine(Fall());
        }

        private IEnumerator Fall()
        {
            _falling = true;
            HorrorFX fx = HorrorFX.Instance;
            ConfinedAudio a = ConfinedAudio.Instance;
            if (a != null && a.Bank != null) a.PlayAt(a.Bank.doorCreak, ladder.position + Vector3.up * 1.5f, 1f, 2f);
            float t = 0f;
            while (t < holdBeforeFall)
            {
                t += Time.deltaTime;
                ladder.position = _pos + Random.insideUnitSphere * 0.008f;
                yield return null;
            }
            ladder.position = _pos;
            if (fx != null && fx.Bank != null) fx.At(fx.Bank.leverClank, ladder.position + Vector3.up * 1.8f, 1f, 2f);

            // tear the hands off the rungs, the ladder is gone
            for (int i = 0; i < rungs.Length; i++)
            {
                ClimbInteractable r = rungs[i];
                if (r == null) continue;
                if (r.isSelected && r.interactionManager != null)
                    for (int k = r.interactorsSelecting.Count - 1; k >= 0; k--) r.interactionManager.SelectExit(r.interactorsSelecting[k], r);
                r.enabled = false;
            }
            PlayerRig.Instance?.Pulse(1f, 0.35f);

            Vector3 away = awayFromWall; away.y = 0f; away.Normalize();
            Vector3 axis = Vector3.Cross(Vector3.up, away);
            float angle = 0f, speed = 0f;
            while (angle < fallAngle)
            {
                speed += 260f * Time.deltaTime;                      // accelerating, like gravity
                float step = Mathf.Min(speed * Time.deltaTime, fallAngle - angle);
                angle += step;
                ladder.RotateAround(_pos, axis, step);
                yield return null;
            }
            if (fx != null && fx.Bank != null) fx.At(fx.Bank.ladderFall, _pos + away * 1.6f, 1f, 3f);
            if (a != null && a.Bank != null) a.PlayAt(a.Bank.splash, _pos + away * 1.8f, 1f, 3f);
            fx?.Shake(0.55f, 0.7f);
            for (int i = 0; i < _ladderMats.Count; i++) _ladderMats[i].SetColor(Emission, Color.black);
            if (ladderGlow != null) ladderGlow.intensity = 0f;
            if (brickGlow != null) brickGlow.enabled = true;
            _fallen = true;
            _falling = false;
            ConfinedDirector.Current?.Toast(fallToast, 6f);
            ConfinedDirector.Current?.SetObjective("Climb the shining bricks in the wall up to the ledge.");
        }

        public void CaptureSectionStart() { }

        public void RestoreSectionStart()
        {
            StopAllCoroutines();
            _fallen = _falling = false;
            if (ladder != null) ladder.SetPositionAndRotation(_pos, _rot);
            if (rungs != null) for (int i = 0; i < rungs.Length; i++) if (rungs[i] != null) rungs[i].enabled = true;
            for (int i = 0; i < _brickMats.Count; i++) _brickMats[i].SetColor(Emission, _brickBase[i]);
            if (brickGlow != null) brickGlow.enabled = false;
        }

#if UNITY_EDITOR
        public void EditorConfigure(Transform l, ClimbInteractable[] r, Renderer[] lr, Renderer[] br, Light lg, Light bg, Vector3 away)
        {
            ladder = l; rungs = r; ladderRenderers = lr; brickRenderers = br; ladderGlow = lg; brickGlow = bg; awayFromWall = away;
        }
#endif
    }
}
