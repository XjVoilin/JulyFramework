using UnityEditor;
using UnityEngine;

namespace July.Rendering.URP.Editor
{
    public sealed class MatCapGlassShaderGUI : ShaderGUI
    {
        public override void OnGUI(MaterialEditor editor, MaterialProperty[] properties)
        {
            void Draw(string name, string label, string tooltip = "")
            {
                editor.ShaderProperty(FindProperty(name, properties), new GUIContent(label, tooltip));
            }

            EditorGUILayout.LabelField("玻璃表面", EditorStyles.boldLabel);
            Draw("_BaseMap", "底色贴图 B");
            Draw("_BaseColor", "玻璃颜色与不透明度", "Alpha 调节玻璃的基础不透明度。");
            Draw("_AlphaMap", "不透明度遮罩", "R 与 A 相乘，控制基础不透明度。");
            Draw("_NormalMap", "法线贴图 N");
            Draw("_NormalScale", "法线强度");

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("MatCap 反光", EditorStyles.boldLabel);
            Draw("_RoughnessMap", "混合贴图 M", "A 通道控制局部反光覆盖。遮罩强度为 1 时，黑色去掉反光，白色保留。");
            var matcap = FindProperty("_Matcap", properties);
            editor.TexturePropertySingleLine(
                new GUIContent("反光图 / 遮罩强度", "选择 MatCap 反光图，拖动右侧滑杆调节 M 图 A 通道的遮罩强度。0 忽略遮罩，1 按原图遮罩，2 加强遮挡。"),
                matcap, FindProperty("_MatcapMaskStrength", properties));
            Draw("_MatcapScale", "反光强度", "调节整体反光亮度。");
            editor.TextureScaleOffsetProperty(matcap);
            Draw("_MatcapTint", "反光颜色");
            Draw("_MatcapDarkRetention", "暗面反光保留率");
            Draw("_ReflectionOpacity", "反光对不透明度的贡献");

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("边光", EditorStyles.boldLabel);
            Draw("_RimStrength", "边光强度");
            Draw("_RimWidth", "边光宽度");
            Draw("_RimColor", "边光颜色");
            Draw("_RimOpacity", "边光对不透明度的贡献");

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("渲染设置", EditorStyles.boldLabel);
            Draw("_Cull", "面剔除");
            editor.RenderQueueField();
            editor.EnableInstancingField();
            editor.DoubleSidedGIField();
        }
    }
}
