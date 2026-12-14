// PlayerRigPreview.prefab(Unity 2D Animation 리그) -> Spine 4.3 skeleton JSON + atlas 생성.
// 메뉴: Tools/Spine/Rebuild PlayerNew
// 물리 컨스트레인트 없음. 망토/두건은 키 애니메이션으로만 움직임.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.U2D;

public static class PlayerNewSpineBuilder {
	const string Prefab = "Assets/5.Animation/Characters/Player/RigPreview/PlayerRigPreview.prefab";
	const string OutDir = "Assets/5.Animation/Characters/Player/Spine/PlayerNew";
	const float AtlasScale = 0.5f, U = 100f; // Spine 단위 = Unity 단위 * 100

	static readonly Dictionary<string, string> BoneMap = new() {
		{"Motion","root"},{"Hips","hip"},{"Spine","torso"},{"Belt","belt"},{"Chest","chest"},
		{"Shoulder_ScreenLeft","arm_B_upper"},{"Elbow_ScreenLeft","arm_B_lower"},{"Wrist_ScreenLeft","hand_B"},{"WeaponSocket","socket_weapon"},
		{"Shoulder_ScreenRight","arm_F_upper"},{"Elbow_ScreenRight","arm_F_lower"},{"Wrist_ScreenRight","hand_F"},
		{"Neck","neck"},{"Head","head"},{"BandanaTail","bandana"},{"Cape","cape_1"},{"CapeLower","cape_2"},
		{"Hip_ScreenLeft","leg_B_thigh"},{"Knee_ScreenLeft","leg_B_shin"},{"Ankle_ScreenLeft","foot_B"},
		{"Hip_ScreenRight","leg_F_thigh"},{"Knee_ScreenRight","leg_F_shin"},{"Ankle_ScreenRight","foot_F"}};
	static readonly Dictionary<string, string> SlotMap = new() {
		{"Rob_RigMesh","cape"},{"01_Pelvis_RigMesh","pelvis"},{"02_Thigh_ScreenLeft_RigMesh","leg_B_thigh"},{"04_Shin_ScreenLeft_RigMesh","leg_B_shin"},
		{"06_Foot_ScreenLeft_RigMesh","foot_B"},{"03_Thigh_ScreenRight_RigMesh","leg_F_thigh"},{"05_Shin_ScreenRight_RigMesh","leg_F_shin"},
		{"07_Foot_ScreenRight_RigMesh","foot_F"},{"Left_Wrist_RigMesh","arm_B_lower"},{"Left_hand_RigMesh","hand_B"},{"WeaponArt","weapon_back"},
		{"Neck_RigMesh","neck"},{"Right_Wrist_RigMesh","arm_F_lower"},{"Upper_Body_RigMesh","torso"},{"Left_Humerus_RigMesh","arm_B_upper"},
		{"Right_Humerus_RigMesh","arm_F_upper"},{"BandanaTail_RigMesh","bandana"},{"Roap_RigMesh","rope"},{"Head_RigMesh","head"},{"Right_hand_RigMesh","hand_F"}};

	static string F(float v) => Math.Round(v, 3).ToString("0.###", CultureInfo.InvariantCulture);

	[MenuItem("Tools/Spine/Rebuild PlayerNew")]
	public static void Build() {
		var root = PrefabUtility.LoadPrefabContents(Prefab);
		try { BuildFrom(root.transform); } finally { PrefabUtility.UnloadPrefabContents(root); }
		AssetDatabase.Refresh();
		var sda = AssetDatabase.LoadAssetAtPath<Spine.Unity.SkeletonDataAsset>(OutDir + "/PlayerNew_SkeletonData.asset");
		if (sda != null) sda.Clear();
		Debug.Log("[PlayerNewSpineBuilder] rebuilt " + OutDir);
	}

	static void BuildFrom(Transform rig) {
		var motion = rig.Find("Motion");
		var bones = new List<Transform>();
		void Walk(Transform t) { if (BoneMap.ContainsKey(t.name)) bones.Add(t); foreach (Transform c in t) Walk(c); }
		Walk(motion);

		// IK 자식 본(shin)은 x축이 다음 관절을 향해야 2본 IK가 정상 동작
		var rot = new Dictionary<string, float>();
		foreach (var t in bones) if (BoneMap[t.name].EndsWith("_shin")) { var c = FirstBoneChild(t); rot[t.name] = Mathf.Atan2(c.localPosition.y, c.localPosition.x) * Mathf.Rad2Deg; }
		Vector3 ToLocal(string bone, Vector3 v) => rot.TryGetValue(bone, out var a) ? Quaternion.Euler(0, 0, -a) * v : v;

		var idx = new Dictionary<string, int>();
		var bj = new List<string>();
		foreach (var t in bones) {
			idx[BoneMap[t.name]] = bj.Count;
			var s = $"{{\"name\":\"{BoneMap[t.name]}\"";
			if (t != motion) {
				var lp = ToLocal(t.parent.name, t.localPosition * U);
				s += $",\"parent\":\"{BoneMap[t.parent.name]}\",\"x\":{F(lp.x)},\"y\":{F(lp.y)}";
				if (rot.TryGetValue(t.name, out var a)) s += $",\"rotation\":{F(a)}";
				var c = FirstBoneChild(t);
				if (c != null) s += $",\"length\":{F(c.localPosition.magnitude * U)}";
				if (t.name.StartsWith("Ankle")) s += ",\"inherit\":\"noRotationOrReflection\"";
			}
			bj.Add(s + "}");
		}
		var ankle = new Dictionary<string, Vector2>();
		foreach (var side in new[] { "B", "F" }) {
			var p = motion.InverseTransformPoint(bones.Find(b => BoneMap[b.name] == "foot_" + side).position) * U;
			ankle[side] = p; idx["ik_foot_" + side] = bj.Count;
			bj.Add($"{{\"name\":\"ik_foot_{side}\",\"parent\":\"root\",\"x\":{F(p.x)},\"y\":{F(p.y)},\"color\":\"ff3f00ff\"}}");
		}

		var renderers = new List<SpriteRenderer>(rig.GetComponentsInChildren<SpriteRenderer>(true));
		renderers.Sort((a, b) => a.sortingOrder.CompareTo(b.sortingOrder)); // 수용된 조립 순서 그대로 draw order
		var crops = new List<Texture2D>(); var names = new List<string>();
		var slots = new List<string>(); var atts = new List<string>(); string weapon = "";
		foreach (var sr in renderers) {
			if (!SlotMap.TryGetValue(sr.name, out var slot)) continue;
			var sp = sr.sprite; var tex = sp.texture; int W = tex.width, H = tex.height;
			var skin = sr.GetComponent("SpriteSkin");
			var uvs = sp.GetVertexAttribute<Vector2>(VertexAttribute.TexCoord0);
			Rect crop = sp.rect;
			if (skin != null) {
				float x0 = 1e9f, y0 = 1e9f, x1 = -1e9f, y1 = -1e9f;
				foreach (var u in uvs) { x0 = Mathf.Min(x0, u.x * W); x1 = Mathf.Max(x1, u.x * W); y0 = Mathf.Min(y0, u.y * H); y1 = Mathf.Max(y1, u.y * H); }
				x0 = Mathf.Max(0, Mathf.Floor(x0) - 2); y0 = Mathf.Max(0, Mathf.Floor(y0) - 2); x1 = Mathf.Min(W, Mathf.Ceil(x1) + 2); y1 = Mathf.Min(H, Mathf.Ceil(y1) + 2);
				crop = new Rect(x0, y0, x1 - x0, y1 - y0);
			}
			var img = Crop(tex, crop, out var o);
			crops.Add(img); names.Add(slot);
			string bone;
			if (skin != null) {
				var pos = sp.GetVertexAttribute<Vector3>(VertexAttribute.Position);
				var bw = sp.GetVertexAttribute<BoneWeight>(VertexAttribute.BlendWeight);
				var ind = sp.GetIndices(); var bp = sp.GetBindPoses();
				var bts = (Transform[])skin.GetType().GetProperty("boneTransforms").GetValue(skin);
				var tot = new float[bts.Length];
				var uvJ = new StringBuilder(); var vJ = new StringBuilder();
				for (int i = 0; i < pos.Length; i++) {
					if (i > 0) { uvJ.Append(','); vJ.Append(','); }
					uvJ.Append(F((uvs[i].x * W - o.x) / o.width)).Append(',').Append(F(1f - (uvs[i].y * H - o.y) / o.height));
					var w = bw[i]; int[] bi = { w.boneIndex0, w.boneIndex1, w.boneIndex2, w.boneIndex3 }; float[] ww = { w.weight0, w.weight1, w.weight2, w.weight3 };
					float sum = 0; int cnt = 0;
					for (int k = 0; k < 4; k++) if (ww[k] > 0.01f && BoneMap.ContainsKey(bts[bi[k]].name)) { sum += ww[k]; cnt++; }
					vJ.Append(cnt);
					for (int k = 0; k < 4; k++) if (ww[k] > 0.01f && BoneMap.ContainsKey(bts[bi[k]].name)) {
						var bt = bts[bi[k]]; var lp = ToLocal(bt.name, bp[bi[k]].MultiplyPoint3x4(pos[i]) * U); float nw = ww[k] / sum; tot[bi[k]] += nw;
						vJ.Append(',').Append(idx[BoneMap[bt.name]]).Append(',').Append(F(lp.x)).Append(',').Append(F(lp.y)).Append(',').Append(F(nw));
					}
				}
				int best = 0; for (int k = 1; k < tot.Length; k++) if (tot[k] > tot[best]) best = k;
				bone = BoneMap[bts[best].name];
				atts.Add($"\"{slot}\":{{\"{slot}\":{{\"type\":\"mesh\",\"uvs\":[{uvJ}],\"triangles\":[{string.Join(",", ind)}],\"vertices\":[{vJ}],\"hull\":0,\"width\":{F(o.width)},\"height\":{F(o.height)}}}}}");
			} else { // 무기: region attachment, 스킨 교체 대상
				bone = "socket_weapon";
				var lp = sr.transform.localPosition * U; float sc = sr.transform.localScale.x * U / sp.pixelsPerUnit;
				weapon = $"\"{slot}\":{{\"weapon\":{{\"path\":\"weapon_back\",\"x\":{F(lp.x)},\"y\":{F(lp.y)},\"scaleX\":{F(sc * sp.rect.width / o.width)},\"scaleY\":{F(sc * sp.rect.height / o.height)},\"width\":{F(o.width)},\"height\":{F(o.height)}}}}}";
			}
			slots.Add($"{{\"name\":\"{slot}\",\"bone\":\"{bone}\",\"attachment\":\"{(slot == "weapon_back" ? "weapon" : slot)}\"}}");
		}
		slots.Add("{\"name\":\"weapon_front\",\"bone\":\"socket_weapon\"}"); // 공격 시 앞 레이어용 (attachment 키로 전환)

		Directory.CreateDirectory(OutDir);
		WriteAtlas(crops, names);
		var cons = "[{\"type\":\"ik\",\"name\":\"ik_leg_B\",\"bones\":[\"leg_B_thigh\",\"leg_B_shin\"],\"target\":\"ik_foot_B\",\"bendPositive\":true,\"softness\":1}," +
			"{\"type\":\"ik\",\"name\":\"ik_leg_F\",\"bones\":[\"leg_F_thigh\",\"leg_F_shin\"],\"target\":\"ik_foot_F\",\"bendPositive\":true,\"softness\":1}]";
		var json = "{\"skeleton\":{\"hash\":\"" + DateTime.Now.Ticks + "\",\"spine\":\"4.3.00\",\"x\":-70,\"y\":-2,\"width\":140,\"height\":250,\"fps\":60},\n" +
			"\"bones\":[\n" + string.Join(",\n", bj) + "],\n\"slots\":[\n" + string.Join(",\n", slots) + "],\n\"constraints\":" + cons + ",\n" +
			"\"skins\":[{\"name\":\"default\",\"attachments\":{\n" + string.Join(",\n", atts) + "}},\n{\"name\":\"weapon/sword\",\"attachments\":{" + weapon + "}}],\n" +
			"\"events\":{\"footstep\":{},\"hit_open\":{},\"hit_close\":{}},\n\"animations\":" + PlayerNewSpineAnims.Build(ankle) + "}";
		File.WriteAllText(OutDir + "/PlayerNew.json", json);
	}

	static Transform FirstBoneChild(Transform t) { foreach (Transform c in t) if (BoneMap.ContainsKey(c.name)) return c; return null; }

	// 소스 텍스처(읽기 불가 가능) -> 축소 크롭. o = 실제 크롭 영역(소스 px)
	static Texture2D Crop(Texture2D tex, Rect crop, out Rect o) {
		int sw = Mathf.RoundToInt(tex.width * AtlasScale), sh = Mathf.RoundToInt(tex.height * AtlasScale);
		int cx = Mathf.FloorToInt(crop.x * AtlasScale), cy = Mathf.FloorToInt(crop.y * AtlasScale);
		int cw = Mathf.Min(sw - cx, Mathf.CeilToInt(crop.width * AtlasScale)), ch = Mathf.Min(sh - cy, Mathf.CeilToInt(crop.height * AtlasScale));
		var rt = RenderTexture.GetTemporary(sw, sh, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
		Graphics.Blit(tex, rt); var prev = RenderTexture.active; RenderTexture.active = rt;
		var img = new Texture2D(cw, ch, TextureFormat.RGBA32, false, false);
		img.ReadPixels(new Rect(cx, cy, cw, ch), 0, 0); img.Apply();
		RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
		o = new Rect(cx / AtlasScale, cy / AtlasScale, cw / AtlasScale, ch / AtlasScale);
		return img;
	}

	static void WriteAtlas(List<Texture2D> crops, List<string> names) {
		var atlas = new Texture2D(16, 16, TextureFormat.RGBA32, false, false);
		var rects = atlas.PackTextures(crops.ToArray(), 2, 2048, false);
		int AW = atlas.width, AH = atlas.height;
		var sb = new StringBuilder($"PlayerNew.png\nsize:{AW},{AH}\nfilter:Linear,Linear\npma:false\n");
		for (int i = 0; i < rects.Length; i++) {
			int x = Mathf.RoundToInt(rects[i].x * AW), w = Mathf.RoundToInt(rects[i].width * AW), h = Mathf.RoundToInt(rects[i].height * AH);
			int y = AH - Mathf.RoundToInt(rects[i].y * AH) - h;
			if (w != crops[i].width) Debug.LogWarning("[PlayerNewSpineBuilder] atlas shrunk region: " + names[i]);
			sb.Append($"{names[i]}\nbounds:{x},{y},{w},{h}\n");
		}
		File.WriteAllBytes(OutDir + "/PlayerNew.png", atlas.EncodeToPNG());
		File.WriteAllText(OutDir + "/PlayerNew.atlas.txt", sb.ToString());
	}
}
