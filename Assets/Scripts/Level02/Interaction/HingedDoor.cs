using System;
using System.Collections;
using UnityEngine;

namespace FearExposure.Confined
{
    /// <summary>
    /// A door leaf that swings about a hinge transform (bunker door at the end of Section 2, the push-bar exit
    /// door in Section 5). The hinge sits at the door edge; its CLOSED rotation is the one in the scene.
    /// The door's collider blocks the way while closed and is turned off once it is open.
    /// </summary>
    public class HingedDoor : MonoBehaviour
    {
        [SerializeField] private Transform hinge;
        [SerializeField] private Vector3 localAxis = Vector3.up;
        [SerializeField] private float openAngle = 100f;
        [SerializeField] private float openSeconds = 2.2f;
        [SerializeField] private AnimationCurve curve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        [SerializeField] private Collider[] blockers;
        [SerializeField] private AudioClip openClip;
        [SerializeField] private AudioClip closeClip;

        public event Action Opened;
        public bool IsOpen { get; private set; }

        private Quaternion _closed;
        private bool _ready;
        private Coroutine _anim;

        private void Awake() { Init(); }

        private void Init()
        {
            if (_ready) return;
            _ready = true;
            if (hinge == null) hinge = transform;
            _closed = hinge.localRotation;
        }

        public void Open() { Swing(true); }
        public void Close() { Swing(false); }

        public void SetImmediate(bool open)
        {
            Init();
            if (_anim != null) StopCoroutine(_anim);
            _anim = null;
            IsOpen = open;
            hinge.localRotation = open ? _closed * Quaternion.AngleAxis(openAngle, localAxis) : _closed;
            SetBlockers(!open);
        }

        private void Swing(bool open)
        {
            Init();
            if (IsOpen == open) return;
            IsOpen = open;
            if (_anim != null) StopCoroutine(_anim);
            _anim = StartCoroutine(SwingRoutine(open));
            ConfinedAudio a = ConfinedAudio.Instance;
            AudioClip clip = open ? openClip : closeClip;
            if (clip == null && a != null && a.Bank != null) clip = open ? a.Bank.doorCreak : a.Bank.metalSlam;
            if (a != null) a.PlayAt(clip, hinge.position, 1f, 2.5f);
        }

        private IEnumerator SwingRoutine(bool open)
        {
            if (open) SetBlockers(false);
            Quaternion from = hinge.localRotation;
            Quaternion to = open ? _closed * Quaternion.AngleAxis(openAngle, localAxis) : _closed;
            float t = 0f;
            while (t < 1f)
            {
                t += Time.deltaTime / Mathf.Max(0.05f, openSeconds);
                hinge.localRotation = Quaternion.Slerp(from, to, curve.Evaluate(Mathf.Clamp01(t)));
                yield return null;
            }
            if (!open) SetBlockers(true);
            _anim = null;
            if (open && Opened != null) Opened();
        }

        private void SetBlockers(bool on)
        {
            if (blockers == null) return;
            for (int i = 0; i < blockers.Length; i++) if (blockers[i] != null) blockers[i].enabled = on;
        }

#if UNITY_EDITOR
        public void EditorConfigure(Transform h, Vector3 axis, float angle, float seconds, Collider[] block)
        {
            hinge = h; localAxis = axis; openAngle = angle; openSeconds = seconds; blockers = block;
        }
#endif
    }
}
