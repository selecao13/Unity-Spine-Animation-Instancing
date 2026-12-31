using Spine;
using Spine.Unity;
using Spine.Unity.Editor;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Editor = UnityEditor.Editor;
using Icons = Spine.Unity.Editor.SpineEditorUtilities.Icons;

namespace Spine.Instancing
{

	public class SkeletonInstancingBakingWindow : EditorWindow
	{
		const bool IsUtilityWindow = true;

		[MenuItem("CONTEXT/SkeletonDataAsset/Skeleton Instancing Baking", false, 5000)]
		public static void Init(MenuCommand command)
		{
			SkeletonInstancingBakingWindow window = EditorWindow.GetWindow<SkeletonInstancingBakingWindow>(IsUtilityWindow);
			window.minSize = new Vector2(330f, 530f);
			window.maxSize = new Vector2(600f, 1000f);
			window.titleContent = new GUIContent("Skeleton Instancing Baking", Icons.spine);
			window.skeletonDataAsset = command.context as SkeletonDataAsset;
			window.Show();
		}

		public SkeletonDataAsset skeletonDataAsset;
		[SpineSkin(dataField: "skeletonDataAsset")]
		public string skinToBake = "default";

		// Settings
		bool flipX = false;
		bool flipY = false;
		int  bakeFPS = 30;
		float slotZSpacing = InstacingMeshGenerator.Settings.DefaultZSpacing;
		bool bakePhysics = true;
		bool showPhysicsSettings = true;
		SkeletonInstancingPhysicsBakeSettings physicsBakeSettings;
		PhysicsBakeSettings physicsSettings = new PhysicsBakeSettings();
		bool showBakeBones = true;
		Vector2 bakeBoneScroll;
		readonly List<string> bakeBoneNames = new List<string>();

		SerializedObject so;
		Skin bakeSkin;


		void DataAssetChanged()
		{
			bakeSkin = null;
			bakeBoneNames.Clear();
		}

		void OnGUI()
		{
			so = so ?? new SerializedObject(this);

			EditorGUIUtility.wideMode = true;
			EditorGUILayout.LabelField("Spine Skeleton GPU Animation Prefab Baking", EditorStyles.boldLabel);

			EditorGUI.BeginChangeCheck();
			SerializedProperty skeletonDataAssetProperty = so.FindProperty("skeletonDataAsset");
			EditorGUILayout.PropertyField(skeletonDataAssetProperty, new GUIContent("SkeletonDataAsset", Icons.spine));
			if (EditorGUI.EndChangeCheck())
			{
				so.ApplyModifiedProperties();
				DataAssetChanged();
			}
			EditorGUILayout.Space();

			if (skeletonDataAsset == null) return;
			SkeletonData skeletonData = skeletonDataAsset.GetSkeletonData(false);
			if (skeletonData == null) return;
			bool hasExtraSkins = skeletonData.Skins.Count > 1;

			using (new SpineInspectorUtility.BoxScope(false))
			{
				EditorGUILayout.LabelField(skeletonDataAsset.name, EditorStyles.boldLabel);
				using (new SpineInspectorUtility.IndentScope())
				{
					EditorGUILayout.LabelField(new GUIContent("Bones: " + skeletonData.Bones.Count, Icons.bone));
					EditorGUILayout.LabelField(new GUIContent("Slots: " + skeletonData.Slots.Count, Icons.slotRoot));

					if (hasExtraSkins)
					{
						EditorGUILayout.LabelField(new GUIContent("Skins: " + skeletonData.Skins.Count, Icons.skinsRoot));
						EditorGUILayout.LabelField(new GUIContent("Current skin attachments: " + (bakeSkin == null ? 0 : bakeSkin.Attachments.Count), Icons.skinPlaceholder));
					}
					else if (skeletonData.Skins.Count == 1)
					{
						EditorGUILayout.LabelField(new GUIContent("Skins: 1 (only default Skin)", Icons.skinsRoot));
					}

					int totalAttachments = 0;
					foreach (Skin s in skeletonData.Skins)
						totalAttachments += s.Attachments.Count;
					EditorGUILayout.LabelField(new GUIContent("Total Attachments: " + totalAttachments, Icons.genericAttachment));
				}
			}
			using (new SpineInspectorUtility.BoxScope(false))
			{
				EditorGUILayout.LabelField("Animations", EditorStyles.boldLabel);
				EditorGUILayout.LabelField(new GUIContent("Animations: " + skeletonData.Animations.Count, Icons.animation));
			}

			using (new SpineInspectorUtility.BoxScope(false))
			{
				EditorGUILayout.LabelField("Bake Settings", EditorStyles.boldLabel);
				flipX = EditorGUILayout.Toggle("FlipX", flipX);
				flipY = EditorGUILayout.Toggle("FlipY", flipY);
				bakeFPS = EditorGUILayout.IntField("Bake FPS", bakeFPS);
				slotZSpacing = EditorGUILayout.Slider(new GUIContent("Slot Z Spacing", "相邻 slot 之间的 Z 轴距离。通常使用负值，避免绘制顺序相同的网格发生深度冲突。"), slotZSpacing, -0.1f, 0f);
				showBakeBones = EditorGUILayout.Foldout(showBakeBones, new GUIContent("Bake Bones", "勾选需要烘焙逐帧骨骼信息的骨骼（可多选）。未勾选时不烘焙任何骨骼数据。"), true);
				if (showBakeBones)
				{
					using (new SpineInspectorUtility.IndentScope())
					{
						using (new EditorGUILayout.HorizontalScope())
						{
							if (GUILayout.Button("Clear", GUILayout.Width(60)))
							{
								bakeBoneNames.Clear();
							}
							if (GUILayout.Button("Select All", GUILayout.Width(80)))
							{
								bakeBoneNames.Clear();
								for (int i = 0; i < skeletonData.Bones.Count; i++)
									bakeBoneNames.Add(skeletonData.Bones.Items[i].Name);
							}
							EditorGUILayout.LabelField("Selected: " + bakeBoneNames.Count + " / " + skeletonData.Bones.Count);
						}
						using (var scrollView = new EditorGUILayout.ScrollViewScope(bakeBoneScroll, GUILayout.MaxHeight(160f)))
						{
							bakeBoneScroll = scrollView.scrollPosition;
							for (int i = 0; i < skeletonData.Bones.Count; i++)
							{
								var boneName = skeletonData.Bones.Items[i].Name;
								bool selected = bakeBoneNames.Contains(boneName);
								bool newSelected = EditorGUILayout.ToggleLeft(boneName, selected);
								if (newSelected != selected)
								{
									if (newSelected)
										bakeBoneNames.Add(boneName);
									else
										bakeBoneNames.Remove(boneName);
								}
							}
						}
					}
				}
				if (skeletonData.PhysicsConstraints.Count > 0)
				{
					bakePhysics = EditorGUILayout.Toggle(new GUIContent("Bake Physics", "烘焙时是否推进 Spine 动力学（物理约束）。关闭后约束不参与烘焙。"), bakePhysics);
					if (bakePhysics)
					{
						showPhysicsSettings = EditorGUILayout.Foldout(showPhysicsSettings, "Physics Loop Settings", true);
						if (showPhysicsSettings)
						{
							using (new SpineInspectorUtility.IndentScope())
							{
								EditorGUI.BeginChangeCheck();
								physicsBakeSettings = (SkeletonInstancingPhysicsBakeSettings)EditorGUILayout.ObjectField("Physics Bake Settings", physicsBakeSettings, typeof(SkeletonInstancingPhysicsBakeSettings), false);
								if (EditorGUI.EndChangeCheck() && physicsBakeSettings != null
									&& physicsBakeSettings.defaults == null)
								{
									physicsBakeSettings.defaults = physicsSettings;
									EditorUtility.SetDirty(physicsBakeSettings);
								}
								if (physicsBakeSettings != null)
								{
									EditorGUILayout.HelpBox("已指定 Physics Bake Settings 资源：使用资源中的默认值/按动画覆盖，下面的参数不生效。", MessageType.Info);
								}
								else
								{
									physicsSettings.minWarmupLoops = EditorGUILayout.IntSlider(new GUIContent("Min Warm-up loops", "记录前连续播放动画的最少循环数。"), physicsSettings.minWarmupLoops, 1, 64);
									physicsSettings.maxWarmupLoops = EditorGUILayout.IntSlider(new GUIContent("Max Warm-up loops", "预热循环上限；物理状态收敛后提前结束。"), physicsSettings.maxWarmupLoops, physicsSettings.minWarmupLoops, 64);
									physicsSettings.convergenceEpsilon = EditorGUILayout.FloatField(new GUIContent("Converge epsilon", "相邻两轮预热在首帧处骨骼世界坐标的最大变化小于该值时视为收敛。"), physicsSettings.convergenceEpsilon);
									physicsSettings.seamBlendSeconds = EditorGUILayout.Slider(new GUIContent("Seam blend (s)", "循环闭合修正的时长；把末尾若干帧的物理偏移平滑过渡回首帧。"), physicsSettings.seamBlendSeconds, 0f, 1f);
									physicsSettings.enableLoopClosure = EditorGUILayout.Toggle(new GUIContent("Enable Loop Closure", "关闭后只做预热，不收敛的资产回绕处仍会跳变。"), physicsSettings.enableLoopClosure);
									physicsSettings.logDiagnostics = EditorGUILayout.Toggle(new GUIContent("Log Diagnostics", "烘焙时打印预热残余与闭合修正量。"), physicsSettings.logDiagnostics);
								}
							}
						}
					}
				}
			}

			if (!string.IsNullOrEmpty(skinToBake) && UnityEngine.Event.current.type == EventType.Repaint)
				bakeSkin = skeletonData.FindSkin(skinToBake) ?? skeletonData.DefaultSkin;

			EditorGUILayout.Space();
			Texture2D prefabIcon = EditorGUIUtility.FindTexture("PrefabModel Icon");

			if (hasExtraSkins)
			{
				EditorGUI.BeginChangeCheck();
				EditorGUILayout.PropertyField(so.FindProperty("skinToBake"));
				if (EditorGUI.EndChangeCheck())
				{
					so.ApplyModifiedProperties();
					Repaint();
				}

				if (SpineInspectorUtility.LargeCenteredButton(new GUIContent(string.Format("Bake Skeleton with Skin ({0})", (bakeSkin == null ? "default" : bakeSkin.Name)), prefabIcon)))
				{
					SkeletonInstancingBaker.Bake(skeletonDataAsset, new ExposedList<Skin>(new[] { bakeSkin }), bakeFPS, flipX, flipY, bakePhysics: bakePhysics, physicsSettings: physicsBakeSettings, slotZSpacing: slotZSpacing, bakeBoneNames: bakeBoneNames);
				}

				if (SpineInspectorUtility.LargeCenteredButton(new GUIContent(string.Format("Bake All ({0} skins)", skeletonData.Skins.Count), prefabIcon)))
				{
					SkeletonInstancingBaker.Bake(skeletonDataAsset, skeletonData.Skins, bakeFPS, flipX, flipY, bakePhysics: bakePhysics, physicsSettings: physicsBakeSettings, slotZSpacing: slotZSpacing, bakeBoneNames: bakeBoneNames);
				}
			}
			else
			{
				if (SpineInspectorUtility.LargeCenteredButton(new GUIContent("Bake Skeleton", prefabIcon)))
				{
					SkeletonInstancingBaker.Bake(skeletonDataAsset, new ExposedList<Skin>(new[] { bakeSkin }), bakeFPS, flipX, flipY, bakePhysics: bakePhysics, physicsSettings: physicsBakeSettings, slotZSpacing: slotZSpacing, bakeBoneNames: bakeBoneNames);
				}
			}
		}
	}
}
