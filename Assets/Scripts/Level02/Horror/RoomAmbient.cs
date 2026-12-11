using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// Lights a room that has no baked probes of its own (the tutorial room). The project's Quest render config
    /// has realtime point lights switched off and the nearest baked probes are red-tinted tunnel probes, so the
    /// room's renderers (and the player's hands while inside) get a hand-made neutral light probe instead:
    /// soft ambient plus light from the ceiling. Costs nothing per frame beyond a cheap bounds check.
    /// </summary>
    public class RoomAmbient : MonoBehaviour
    {
        [SerializeField] private Color ambient = new Color(0.42f, 0.43f, 0.46f);
        [SerializeField] private Color ceilingLight = new Color(1f, 0.95f, 0.86f);
        [SerializeField] private float ceilingIntensity = 0.9f;
        [SerializeField] private Bounds roomBounds = new Bounds(new Vector3(0f, 1.5f, 70f), new Vector3(6.4f, 3.4f, 18f));

        private readonly List<Renderer> _room = new List<Renderer>();
        private readonly List<Renderer> _player = new List<Renderer>();
        private readonly List<LightProbeUsage> _playerUsage = new List<LightProbeUsage>();
        private MaterialPropertyBlock _block;
        private SphericalHarmonicsL2[] _sh;
        private bool _playerInside;
        private float _nextCheck, _nextRefresh;

        private void Awake()
        {
            SphericalHarmonicsL2 sh = new SphericalHarmonicsL2();
            sh.AddAmbientLight(ambient);
            sh.AddDirectionalLight(Vector3.up, ceilingLight, ceilingIntensity);
            _sh = new[] { sh };
            _block = new MaterialPropertyBlock();
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r.GetComponentInParent<Canvas>() != null) continue;
                _room.Add(r);
            }
        }

        private void OnEnable() { for (int i = 0; i < _room.Count; i++) Apply(_room[i]); }

        private void Apply(Renderer r)
        {
            if (r == null) return;
            r.lightProbeUsage = LightProbeUsage.CustomProvided;
            r.GetPropertyBlock(_block);
            _block.CopySHCoefficientArraysFrom(_sh);
            r.SetPropertyBlock(_block);
            _block.Clear();
        }

        private void Update()
        {
            if (Time.time < _nextCheck) return;
            _nextCheck = Time.time + 0.25f;
            // a tutorial highlight may replace a renderer's property block: put the probe data back once a second
            if (Time.time >= _nextRefresh) { _nextRefresh = Time.time + 1f; for (int i = 0; i < _room.Count; i++) Apply(_room[i]); }

            PlayerRig rig = PlayerRig.Instance;
            bool inside = rig != null && rig.Head != null && roomBounds.Contains(rig.Head.position);
            if (inside == _playerInside) { if (inside) ReapplyPlayer(); return; }
            _playerInside = inside;
            if (inside) GrabPlayer(rig); else ReleasePlayer();
        }

        private void GrabPlayer(PlayerRig rig)
        {
            _player.Clear(); _playerUsage.Clear();
            foreach (Renderer r in rig.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r.GetComponentInParent<Canvas>() != null) continue;
                if (r.lightProbeUsage != LightProbeUsage.BlendProbes) continue;
                _player.Add(r); _playerUsage.Add(r.lightProbeUsage);
                Apply(r);
            }
        }

        private void ReapplyPlayer() { if (Time.time < _nextRefresh - 0.9f) for (int i = 0; i < _player.Count; i++) Apply(_player[i]); }

        private void ReleasePlayer()
        {
            for (int i = 0; i < _player.Count; i++)
                if (_player[i] != null) _player[i].lightProbeUsage = _playerUsage[i];
            _player.Clear(); _playerUsage.Clear();
        }

        private void OnDisable() { ReleasePlayer(); _playerInside = false; }
    }
}
