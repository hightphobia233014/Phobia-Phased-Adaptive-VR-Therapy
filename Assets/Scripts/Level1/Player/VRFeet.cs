using UnityEngine;
using UnityEngine.Rendering;

namespace FearExposure.Level1
{
    /// <summary>
    /// Shows the player's feet and lower legs. Seeing your own shoes at an edge is one of the strongest
    /// height cues in VR (and the room felt "floaty" without them).
    ///
    /// Lightweight on purpose (no IK, no full body - a body that does not match the real one breaks
    /// presence): two shoes + shins are built from primitives (or your own prefabs), sit on the ground
    /// under the head, turn with the body, and swing in a simple step cycle while the player moves.
    /// They are children of the XR Origin, so they ride the elevator and teleports correctly, and they sit
    /// on the "Ignore Raycast" layer so they never block rays, gravity checks or buttons.
    ///
    /// The shoes are real objects under the XR Origin ("PlayerFeet"), created in edit mode by
    /// UI > Build Panels Into Scenes, so they can be seen and edited without pressing Play.
    /// They are built here only if that object is missing.
    /// </summary>
    public class VRFeet : MonoBehaviour
    {
        [Header("Look")]
        [Tooltip("Optional custom left/right shoe prefabs (pointing +Z, pivot at the sole). Empty = built-in shoes.")]
        [SerializeField] private GameObject leftShoePrefab;
        [SerializeField] private GameObject rightShoePrefab;
        [SerializeField] private Color shoeColor = new Color(0.13f, 0.13f, 0.15f, 1f);
        [SerializeField] private Color soleColor = new Color(0.85f, 0.85f, 0.82f, 1f);
        [SerializeField] private Color trouserColor = new Color(0.16f, 0.2f, 0.3f, 1f);
        [Tooltip("Height of the visible lower leg above the ankle.")]
        [SerializeField] private float shinLength = 0.42f;
        [SerializeField] private bool castShadows = true;

        [Header("Placement")]
        [SerializeField] private float footSeparation = 0.2f;
        [Tooltip("Feet sit slightly behind the eyes, like a real body.")]
        [SerializeField] private float backOffset = 0.1f;
        [Tooltip("The body turns to face where the head looks once the head turns past this angle.")]
        [SerializeField] private float turnThreshold = 40f;
        [SerializeField] private float turnSpeed = 220f;
        [Tooltip("Hide the feet when the head is lower than this (player sitting / crouching very low).")]
        [SerializeField] private float minHeadHeight = 0.6f;

        [Header("Walk cycle")]
        [SerializeField] private float strideLength = 0.32f;
        [SerializeField] private float stepHeight = 0.07f;
        [SerializeField] private float moveThreshold = 0.15f;

        [Header("Scene objects (built by UI > Build Panels Into Scenes)")]
        [SerializeField] private Transform _root;
        [SerializeField] private Transform _left;
        [SerializeField] private Transform _right;
        private bool _builtAtRuntime;
        private float _bodyYaw;
        private float _phase;
        private float _walkBlend;
        private Vector3 _lastPos;
        private bool _hasLast;
        private Material _shoeMat, _soleMat, _legMat;

        private void Start()
        {
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.RigRoot == null) { enabled = false; return; }
            if (_root == null || _left == null || _right == null)
            {
                _builtAtRuntime = true;
                _shoeMat = MakeMaterial(shoeColor);
                _soleMat = MakeMaterial(soleColor);
                _legMat = MakeMaterial(trouserColor);
                Build(rig.RigRoot);
            }
            else if (_root.parent != rig.RigRoot)
            {
                _root.SetParent(rig.RigRoot, true);
            }
            _root.gameObject.SetActive(true);
            if (rig.Head != null) _bodyYaw = rig.HeadYaw;
        }

        private void OnDestroy()
        {
            if (!_builtAtRuntime) return;
            if (_root != null) Destroy(_root.gameObject);
            if (_shoeMat != null) Destroy(_shoeMat);
            if (_soleMat != null) Destroy(_soleMat);
            if (_legMat != null) Destroy(_legMat);
        }

        private void Build(Transform rigRoot)
        {
            _root = new GameObject("PlayerFeet").transform;
            _root.SetParent(rigRoot, false);
            _left = BuildFoot("LeftFoot", leftShoePrefab);
            _right = BuildFoot("RightFoot", rightShoePrefab);
            _left.localPosition = new Vector3(-footSeparation * 0.5f, 0f, -backOffset);
            _right.localPosition = new Vector3(footSeparation * 0.5f, 0f, -backOffset);
            SetLayerRecursive(_root.gameObject, 2); // Ignore Raycast
        }

#if UNITY_EDITOR
        /// <summary>Editor only: (re)creates the shoes as real objects under the scene's XR Origin.</summary>
        public void EditorBake(Material shoe, Material sole, Material leg)
        {
            PlayerRig rig = FindAnyObjectByType<PlayerRig>(FindObjectsInactive.Include);
            if (rig == null) return;
            Transform rigRoot = rig.RigRoot != null ? rig.RigRoot : rig.transform;
            if (_root != null) DestroyImmediate(_root.gameObject);
            Transform old = rigRoot.Find("PlayerFeet");
            if (old != null) DestroyImmediate(old.gameObject);
            _shoeMat = shoe; _soleMat = sole; _legMat = leg;
            Build(rigRoot);
            _shoeMat = _soleMat = _legMat = null;
        }
#endif

        private Transform BuildFoot(string name, GameObject prefab)
        {
            Transform foot = new GameObject(name).transform;
            foot.SetParent(_root, false);

            if (prefab != null)
            {
                GameObject shoe = Instantiate(prefab, foot);
                shoe.transform.localPosition = Vector3.zero;
                shoe.transform.localRotation = Quaternion.identity;
                StripColliders(shoe);
            }
            else
            {
                // Sole, upper, rounded toe, heel.
                Part(PrimitiveType.Cube, foot, new Vector3(0f, 0.012f, 0.03f), new Vector3(0.105f, 0.024f, 0.29f), _soleMat);
                Part(PrimitiveType.Cube, foot, new Vector3(0f, 0.055f, 0.0f), new Vector3(0.095f, 0.065f, 0.2f), _shoeMat);
                Part(PrimitiveType.Sphere, foot, new Vector3(0f, 0.045f, 0.12f), new Vector3(0.1f, 0.07f, 0.13f), _shoeMat);
                Part(PrimitiveType.Cube, foot, new Vector3(0f, 0.09f, -0.07f), new Vector3(0.09f, 0.08f, 0.09f), _shoeMat);
            }

            // Lower leg (trousers), from the ankle up.
            Part(PrimitiveType.Cylinder, foot, new Vector3(0f, 0.1f + shinLength * 0.5f, -0.06f),
                 new Vector3(0.11f, shinLength * 0.5f, 0.11f), _legMat);
            return foot;
        }

        private void Part(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            StripColliders(go);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            Renderer r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = true;
        }

        private static void StripColliders(GameObject go)
        {
            Collider[] cols = go.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (Application.isPlaying) Destroy(cols[i]);
                else DestroyImmediate(cols[i]);
            }
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform t in go.transform) SetLayerRecursive(t.gameObject, layer);
        }

        private static Material MakeMaterial(Color c)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null) s = Shader.Find("Standard");
            Material m = new Material(s);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.25f);
            return m;
        }

        private void LateUpdate()
        {
            PlayerRig rig = PlayerRig.Instance;
            if (_root == null || rig == null || rig.Head == null) return;

            Transform head = rig.Head;
            Vector3 feet = rig.FeetPosition;
            bool visible = head.position.y - feet.y > minHeadHeight;
            if (_root.gameObject.activeSelf != visible) _root.gameObject.SetActive(visible);
            if (!visible) return;

            // Body yaw lags the head, like real shoulders/hips.
            float headYaw = rig.HeadYaw;
            float diff = Mathf.DeltaAngle(_bodyYaw, headYaw);

            // Movement speed measured in the rig's own space, so riding the elevator is not "walking".
            Vector3 localPos = rig.RigRoot.InverseTransformPoint(feet);
            float speed = 0f;
            Vector3 moveDir = Vector3.zero;
            if (_hasLast && Time.deltaTime > 0f)
            {
                Vector3 worldDelta = rig.RigRoot.TransformVector(localPos - _lastPos);
                worldDelta.y = 0f;
                speed = worldDelta.magnitude / Time.deltaTime;
                moveDir = worldDelta;
            }
            // Smooth locomotion moves the rig itself; measure that too.
            Vector3 rigVel = RigVelocity(rig);
            if (rigVel.magnitude > speed) { speed = rigVel.magnitude; moveDir = rigVel; }
            _lastPos = localPos;
            _hasLast = true;

            bool walking = speed > moveThreshold;
            if (walking || Mathf.Abs(diff) > turnThreshold)
                _bodyYaw = Mathf.MoveTowardsAngle(_bodyYaw, headYaw, turnSpeed * Time.deltaTime);

            Quaternion bodyRot = Quaternion.Euler(0f, _bodyYaw, 0f);
            Vector3 fwd = bodyRot * Vector3.forward;
            Vector3 right = bodyRot * Vector3.right;
            Vector3 center = feet - fwd * backOffset;

            _walkBlend = Mathf.MoveTowards(_walkBlend, walking ? 1f : 0f, Time.deltaTime * 4f);
            if (walking) _phase += speed / Mathf.Max(0.05f, strideLength) * Mathf.PI * Time.deltaTime;

            PlaceFoot(_left, center - right * footSeparation * 0.5f, bodyRot, fwd, _phase, rig);
            PlaceFoot(_right, center + right * footSeparation * 0.5f, bodyRot, fwd, _phase + Mathf.PI, rig);
        }

        private Vector3 _prevRigPos;
        private bool _hasPrevRig;
        private Vector3 RigVelocity(PlayerRig rig)
        {
            Vector3 p = rig.RigRoot.position;
            Vector3 v = Vector3.zero;
            // Ignore the rig moving with the elevator cab.
            if (_hasPrevRig && !rig.IsAttached && Time.deltaTime > 0f) v = (p - _prevRigPos) / Time.deltaTime;
            _prevRigPos = p;
            _hasPrevRig = true;
            v.y = 0f;
            if (v.sqrMagnitude > 100f) v = Vector3.zero; // teleport
            return v;
        }

        private void PlaceFoot(Transform foot, Vector3 basePos, Quaternion rot, Vector3 fwd, float phase, PlayerRig rig)
        {
            float swing = Mathf.Sin(phase) * strideLength * 0.5f * _walkBlend;
            float lift = Mathf.Max(0f, Mathf.Cos(phase)) * stepHeight * _walkBlend;
            Vector3 p = basePos + fwd * swing;

            // Stand on whatever is below (floor, glass bridge, cab floor).
            RaycastHit hit;
            if (rig.RaycastGround(p + Vector3.up * 0.5f, 0.9f, out hit))
                p.y = hit.point.y;
            else
                p.y = rig.FeetPosition.y;

            foot.position = p + Vector3.up * lift;
            foot.rotation = rot;
        }
    }
}
