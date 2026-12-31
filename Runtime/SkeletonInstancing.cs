using UnityEngine;

namespace Spine.Instancing
{

    [ExecuteAlways]
    [RequireComponent(typeof(MeshRenderer))]
    [RequireComponent(typeof(MeshFilter))]
    public class SkeletonInstancing : MonoBehaviour
    {

        /// <summary>
        /// Rendering layer bit used by <see cref="SpineInstancingDepthFeature"/> to select
        /// instances that should be rendered in the Spine depth pass.
        /// </summary>
        public const uint DepthRenderingLayerMask = 1u << 31;

        public string animationName
        {
            get
            {
                if (!valid)
                {
                    return m_animationName;
                }
                else
                {
                    if (m_animationSate != null)
                    {
                        var entry = m_animationSate.GetCurrent();
                        return entry == null ? null : entry.animation.name;
                    }
                    return null;
                }
            }
            set
            {
                Initialize(false);
                if (m_animationName == value)
                {
                    TrackEntry entry = animationSate.GetCurrent();
                    if (entry != null && entry.animation.name == value)
                        return;
                }
                m_animationName = value;
                if (string.IsNullOrEmpty(value))
                {
                    animationSate.ClearTrack();
                }
                else
                {
                    var animation = instanceData.FindAnimation(m_animationName);
                    m_animationSate.SetAnimation(animation, loop);
                }
            }
        }

        [SerializeField]
        public SkeletonInstancingDataAsset dataAsset;

        public SkeletonInstancingData instanceData;
        public string startingAnimation { get; set; }
        public bool startingLoop { get; set; }
        public Spine.Instancing.AnimationState animationSate { get { return m_animationSate; } }

        public bool flipX
        {
            get => m_flipX;
            set
            {
                Initialize(false);
                if (m_flipX == value)
                {
                    return;
                }
                m_flipX = value;
                UpdateFlipX();
            }
        }

        public MeshRenderer meshRenderer
        {
            get
            {
                if (m_meshRenderer != null)
                {
                    return m_meshRenderer;
                }
                Initialize(false);
                return m_meshRenderer;
            }
        }

        public MeshFilter meshFilter
        {
            get
            {
                if (m_meshFilter != null)
                {
                    return m_meshFilter;
                }
                Initialize(false);
                return m_meshFilter;
            }
        }

        public Material material
        {
            get
            {
                if (m_material == null && m_meshRenderer != null)
                {
                    m_material = m_meshRenderer.sharedMaterial;
                }
                return m_material;
            }
        }

        public bool loop = false;
        public float timeScale = 1;
        public bool unscaledTime = false;
        public bool forceRenderDepth = false;

        [SerializeField]
        private string m_animationName;
        [SerializeField]
        private bool m_flipX = false;
        private Material m_material;
        private MaterialPropertyBlock m_matBlock;
        private Spine.Instancing.AnimationState m_animationSate;
        private MeshRenderer m_meshRenderer;
        private MeshFilter m_meshFilter;

        [System.NonSerialized] public bool valid = false;

        public int sortingOrder
        {
            get
            {
                return m_meshRenderer.rendererPriority;
            }
            set
            {
                m_meshRenderer.rendererPriority = value;
            }
        }

        private void Awake()
        {
            Initialize(false);
        }

#if UNITY_EDITOR
        private void Start()
        {
            Initialize(false);
        }

        private void OnValidate()
        {
            if (m_meshRenderer == null)
            {
                m_meshRenderer = GetComponent<MeshRenderer>();
            }
            UpdateForceRenderDepth();
        }
#endif

        public void Initialize(bool overwrite)
        {
            if (!overwrite && valid)
            {
                return;
            }
            valid = false;
            if (dataAsset == null || dataAsset.GetSkeletonInstancingData() == null)
            {
                return;
            }
            instanceData = dataAsset.GetSkeletonInstancingData();
            m_matBlock = new MaterialPropertyBlock();
            m_meshRenderer = GetComponent<MeshRenderer>();
            m_meshFilter = GetComponent<MeshFilter>();
            m_material = null;
            m_meshFilter.sharedMesh = instanceData.sharedMesh;
            m_meshRenderer.sharedMaterial = instanceData.sharedMaterial;
            startingLoop = loop;
            m_animationSate = new Spine.Instancing.AnimationState(instanceData);
            m_animationSate.defaultMixDuration = dataAsset.mixDuration;
            if (!string.IsNullOrEmpty(animationName))
            {
                startingAnimation = m_animationName;
                var animation = instanceData.FindAnimation(animationName);
                if (animation != null && animation.IsValid)
                {
                    m_animationSate.SetAnimation(animation, loop);
#if UNITY_EDITOR
                    if (!Application.isPlaying)
                        UpdateAnimation(0f);
#endif
                }
            }
            UpdateFlipX();
            UpdateForceRenderDepth();
            valid = true;
        }

        private void Update()
        {
            if (!valid)
            {
                return;
            }
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                Update(0f);
                return;
            }
#endif
            Update(unscaledTime ? Time.unscaledDeltaTime : Time.deltaTime);
        }

        public void Update(float deltaTime)
        {
            deltaTime *= timeScale;
            UpdateAnimation(deltaTime);
            ApplyAnimation();
        }

        void UpdateAnimation(float deltaTime)
        {
            m_animationSate.Update(deltaTime);
        }

        public void ApplyAnimation()
        {
            m_animationSate.Apply(this);
        }

        public void UpdateFlipX()
        {
            if (m_meshRenderer == null)
            {
                return;
            }
            if (m_matBlock == null)
            {
                m_matBlock = new MaterialPropertyBlock();
            }
            GetPropertyBlock(m_matBlock);
            m_matBlock.SetFloat("FlipX", m_flipX ? -1 : 1);
            SetPropertyBlock(m_matBlock);
        }

        /// <summary>
        /// Adds or removes <see cref="DepthRenderingLayerMask"/> on the MeshRenderer according to
        /// <see cref="forceRenderDepth"/>. Other rendering layers are preserved.
        /// </summary>
        public void UpdateForceRenderDepth()
        {
            if (m_meshRenderer == null)
            {
                return;
            }
            uint layerMask = m_meshRenderer.renderingLayerMask;
            if (forceRenderDepth)
            {
                layerMask |= DepthRenderingLayerMask;
            }
            else
            {
                layerMask &= ~DepthRenderingLayerMask;
            }
            m_meshRenderer.renderingLayerMask = layerMask;
        }

        internal void GetPropertyBlock(MaterialPropertyBlock block)
        {
            m_meshRenderer.GetPropertyBlock(block);
        }

        internal void SetPropertyBlock(MaterialPropertyBlock block)
        {
            m_meshRenderer.SetPropertyBlock(block);
        }

        public int GetCurrentFrame()
        {
            if (!valid)
            {
                return 0;
            }
            if (m_animationSate == null)
            {
                return 0;
            }
            var track = m_animationSate.GetCurrent();
            if (track != null)
            {
                return (int)track.curFrame;
            }
            return 0;
        }

        public Matrix4x4 GetBoneTransform(string boneName)
        {
            var frame = GetCurrentFrame();
            var boneLocalMat = instanceData.GetBoneLocalTransform(boneName, frame, flipX);
            var localToWorld = transform.localToWorldMatrix;
            return localToWorld * boneLocalMat;
        }

        public float GetBoneWorldRot(string boneName)
        {
            var boneTransform = GetBoneTransform(boneName);
            var a = boneTransform.m00;
            var c = boneTransform.m10;
            var worldRotationX = Spine.MathUtils.Atan2Deg(c, a);
            return worldRotationX;
        }

        public Vector3 GetBoneWorldPos(string boneName)
        {
            var boneTransform = GetBoneTransform(boneName);
            return boneTransform.GetPosition();
        }

        public Vector3 GetBoneWorldScale(string boneName)
        {
            var boneTransform = GetBoneTransform(boneName);
            var a = boneTransform.m00;
            var b = boneTransform.m01;
            var c = boneTransform.m10;
            var d = boneTransform.m11;
            var worldScaleX = Mathf.Sqrt(a * a + c * c);
            var worldScaleY = Mathf.Sqrt(b * b + d * d);
            return new Vector3(worldScaleX, worldScaleY, 1);
        }
    }
}
