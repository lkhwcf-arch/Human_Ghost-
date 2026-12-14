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

		// 상체는 수평 어깨 컨트롤 아래 재구성. 원본 그림은 바인드 좌표를 다시 계산해 유지.
		var original = new Dictionary<string, Vector3>();
		foreach (var t in bones) original[t.name] = motion.InverseTransformPoint(t.position) * U;
		var position = new Dictionary<string, Vector3>(original);
		var shoulderCenter = (original["Shoulder_ScreenLeft"] + original["Shoulder_ScreenRight"]) * 0.5f;
		position["ctrl_shoulders"] = shoulderCenter;
		foreach (var side in new[] { "Shoulder_ScreenLeft", "Shoulder_ScreenRight" }) {
			var p = position[side]; p.y = shoulderCenter.y; position[side] = p;
		}
		position["shoulder_B"] = position["Shoulder_ScreenLeft"];
		// IK 정강이·팔 관절의 +X축을 다음 관절에 맞춤. 손목은 전완 축을 기준으로 사용.
		var rot = new Dictionary<string, float>();
		foreach (var t in bones) {
			string name = BoneMap[t.name];
			if (name.EndsWith("_shin") || name.StartsWith("arm_")) {
				var d = position[FirstBoneChild(t).name] - position[t.name];
				rot[t.name] = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
			}
			if (name.StartsWith("hand_")) rot[t.name] = rot[t.parent.name];
		}
		Vector3 ToLocal(string bone, Vector3 v) => rot.TryGetValue(bone, out var a) ? Quaternion.Euler(0, 0, -a) * v : v;

		var idx = new Dictionary<string, int>();
		var bj = new List<string>();
		foreach (var t in bones) {
			idx[BoneMap[t.name]] = bj.Count;
			var s = $"{{\"name\":\"{BoneMap[t.name]}\"";
			if (t != motion) {
				string parent = BoneMap[t.name] == "arm_B_upper" ? "shoulder_B" : BoneMap[t.name] == "arm_F_upper" ? "ctrl_shoulders" : t.parent.name;
				var lp = ToLocal(parent, position[t.name] - position[parent]);
				s += $",\"parent\":\"{(parent == "ctrl_shoulders" || parent == "shoulder_B" ? parent : BoneMap[parent])}\",\"x\":{F(lp.x)},\"y\":{F(lp.y)}";
				rot.TryGetValue(t.name, out var a); rot.TryGetValue(parent, out var pa);
				if (!t.name.StartsWith("Ankle") && a != pa) s += $",\"rotation\":{F(Mathf.DeltaAngle(pa, a))}";
				var c = FirstBoneChild(t);
				if (c != null) s += $",\"length\":{F((position[c.name] - position[t.name]).magnitude)}";
				if (t.name.StartsWith("Ankle")) s += ",\"inherit\":\"noRotationOrReflection\"";
			}
			bj.Add(s + "}");
			if (BoneMap[t.name] == "chest") {
				var p = shoulderCenter - position[t.name]; idx["ctrl_shoulders"] = bj.Count;
				bj.Add($"{{\"name\":\"ctrl_shoulders\",\"parent\":\"chest\",\"x\":{F(p.x)},\"y\":{F(p.y)},\"inherit\":\"onlyTranslation\"}}");
				p = position["shoulder_B"] - shoulderCenter; idx["shoulder_B"] = bj.Count;
				bj.Add($"{{\"name\":\"shoulder_B\",\"parent\":\"ctrl_shoulders\",\"x\":{F(p.x)},\"y\":{F(p.y)}}}");
			}
		}
		var arm = new Dictionary<string, Vector2>();
		foreach (var t in bones) {
			string name = BoneMap[t.name];
			if (name.StartsWith("arm_") || name.StartsWith("hand_")) arm[name] = position[t.name] - position[t.parent.name];
		}
		var ankle = new Dictionary<string, Vector2>();
		foreach (var side in new[] { "B", "F" }) {
			var p = motion.InverseTransformPoint(bones.Find(b => BoneMap[b.name] == "foot_" + side).position) * U;
			ankle[side] = p; idx["ik_foot_" + side] = bj.Count;
			bj.Add($"{{\"name\":\"ik_foot_{side}\",\"parent\":\"root\",\"x\":{F(p.x)},\"y\":{F(p.y)},\"color\":\"ff3f00ff\"}}");
		}

		var renderers = new List<SpriteRenderer>(rig.GetComponentsInChildren<SpriteRenderer>(true));
		// 몸통 → 허리끈 → 팔. 팔이 뒤로 가는 반주기만 Draw Order 키로 몸통 뒤로 이동.
		float Order(SpriteRenderer r) => r.name switch {
			"Roap_RigMesh" => 20.1f, "Left_Wrist_RigMesh" => 20.3f, "WeaponArt" => 20.5f, "Left_hand_RigMesh" => 20.6f, "Right_Wrist_RigMesh" => 21.5f, _ => r.sortingOrder };
		renderers.Sort((a, b) => Order(a).CompareTo(Order(b)));
		var crops = new List<Texture2D>(); var names = new List<string>();
		var slots = new List<string>(); var atts = new List<string>(); string weapon = "";
		int SlotIndex(string name) => slots.FindIndex(x => x.StartsWith($"{{\"name\":\"{name}\"", StringComparison.Ordinal));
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
				var vertexRecords = slot == "arm_B_upper" ? new List<string>() : null;
				for (int i = 0; i < pos.Length; i++) {
					if (i > 0) { uvJ.Append(','); vJ.Append(','); }
					int vertexStart = vJ.Length;
					uvJ.Append(F((uvs[i].x * W - o.x) / o.width)).Append(',').Append(F(1f - (uvs[i].y * H - o.y) / o.height));
					var w = bw[i]; int[] bi = { w.boneIndex0, w.boneIndex1, w.boneIndex2, w.boneIndex3 }; float[] ww = { w.weight0, w.weight1, w.weight2, w.weight3 };
					if (slot.StartsWith("arm_") && slot.EndsWith("_lower")) { // 팔꿈치 분절: 소매(팔꿈치 위)는 위팔, 팔뚝은 아래팔
						int up = Array.FindIndex(bts, x => BoneMap.TryGetValue(x.name, out var n) && n == slot.Replace("_lower", "_upper"));
						int lo = Array.FindIndex(bts, x => BoneMap.TryGetValue(x.name, out var n) && n == slot);
						Vector2 e = rig.InverseTransformPoint(bts[lo].position), d = ((Vector2)rig.InverseTransformPoint(FirstBoneChild(bts[lo]).position) - e).normalized;
						float wl = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-3f, 5f, Vector2.Dot((Vector2)pos[i] - e, d) * U)); // 팔꿈치 앞뒤 8단위에서 블렌드
						bi = new[] { up, lo, 0, 0 }; ww = new[] { 1 - wl, wl, 0, 0 };
						if (slot == "arm_B_lower") { // 오른팔 아래 소매 근위부도 위 소매와 같은 chest→위팔(14..24) 웨이트 장 공유
							int bChest = Array.FindIndex(bts, x => x.name == "Chest");
							var bPoint = motion.InverseTransformPoint(sr.transform.TransformPoint(pos[i])) * U;
							var bDir = (position[FirstBoneChild(bts[up]).name] - position[bts[up].name]).normalized;
							float bAlong = Vector3.Dot(bPoint - position[bts[up].name], bDir);
							float upperBlend = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(14, 24, bAlong));
							bi = new[] { bChest, up, lo, 0 }; ww = new[] { (1 - wl) * (1 - upperBlend), (1 - wl) * upperBlend, wl, 0 };
						}
					}
					if (slot.StartsWith("arm_") && slot.EndsWith("_upper")) { // 어깨 끝은 가슴에 연결, 팔꿈치 쪽으로 위팔 가중치 증가.
						int up = Array.FindIndex(bts, x => BoneMap.TryGetValue(x.name, out var n) && n == slot);
						int chest = Array.FindIndex(bts, x => x.name == "Chest");
						var point = motion.InverseTransformPoint(sr.transform.TransformPoint(pos[i])) * U;
						var d = (position[FirstBoneChild(bts[up]).name] - position[bts[up].name]).normalized;
						float along = Vector3.Dot(point - position[bts[up].name], d);
						// 오른팔은 어깨 캡(along≤14)을 가슴에만 고정하고 14~24에서 위팔로 블렌드(어깨~팔꿈치 약 26이라 팔꿈치 전 위팔 100%). along≤6이면 Left Humerus 뾰족한 윗부분이 drawOrder 전환 때 몸통을 넘어 튀어나옴(GPT 화면 검증). 캡·소매가 같은 웨이트 장을 공유.
						float blend = Mathf.SmoothStep(0, 1, slot == "arm_B_upper" ? Mathf.InverseLerp(14, 24, along) : Mathf.InverseLerp(-6, 14, along));
						bi = new[] { chest, up, 0, 0 }; ww = new[] { 1 - blend, blend, 0, 0 };
					}
					float sum = 0; int cnt = 0;
					for (int k = 0; k < 4; k++) if (ww[k] > 0.01f && BoneMap.ContainsKey(bts[bi[k]].name)) { sum += ww[k]; cnt++; }
					vJ.Append(cnt);
					for (int k = 0; k < 4; k++) if (ww[k] > 0.01f && BoneMap.ContainsKey(bts[bi[k]].name)) {
						var bt = bts[bi[k]];
						bool torsoShoulder = slot == "torso" && BoneMap[bt.name] == "arm_B_upper";
						var bind = bp[bi[k]].MultiplyPoint3x4(pos[i]) * U + original[bt.name] - position[bt.name];
						var lp = torsoShoulder ? motion.InverseTransformPoint(sr.transform.TransformPoint(pos[i])) * U - position["Chest"] : ToLocal(bt.name, bind);
						float nw = ww[k] / sum; tot[bi[k]] += nw;
						vJ.Append(',').Append(idx[torsoShoulder ? "chest" : BoneMap[bt.name]]).Append(',').Append(F(lp.x)).Append(',').Append(F(lp.y)).Append(',').Append(F(nw));
					}
					vertexRecords?.Add(vJ.ToString(vertexStart, vJ.Length - vertexStart));
				}
				int best = 0; for (int k = 1; k < tot.Length; k++) if (tot[k] > tot[best]) best = k;
				bone = BoneMap[bts[best].name];
				if (slot == "arm_B_upper") { // 원본 삼각형을 어깨 캡/움직이는 소매로 분리. 경계 정점 웨이트는 공유.
					var capTriangles = new List<int>(); var armTriangles = new List<int>();
					var origin = position["Shoulder_ScreenLeft"];
					var direction = (position["Elbow_ScreenLeft"] - origin).normalized;
					for (int i = 0; i < ind.Length; i += 3) {
						var center = motion.InverseTransformPoint(sr.transform.TransformPoint((pos[ind[i]] + pos[ind[i + 1]] + pos[ind[i + 2]]) / 3)) * U;
						var part = Vector3.Dot(center - origin, direction) <= 14 ? capTriangles : armTriangles;
						for (int k = 0; k < 3; k++) part.Add(ind[i + k]);
					}
					void AddPart(string name, string owner, List<int> sourceTriangles) {
						if (sourceTriangles.Count == 0) throw new InvalidOperationException("오른팔 어깨 분할 영역이 비어 있습니다.");
						var map = new Dictionary<int, int>(); var triangles = new List<int>();
						var partUV = new List<string>(); var partVertices = new List<string>();
						foreach (int vertex in sourceTriangles) {
							if (!map.TryGetValue(vertex, out int remapped)) {
								remapped = map.Count; map[vertex] = remapped;
								partUV.Add(F((uvs[vertex].x * W - o.x) / o.width) + "," + F(1 - (uvs[vertex].y * H - o.y) / o.height));
								partVertices.Add(vertexRecords[vertex]);
							}
							triangles.Add(remapped);
						}
						atts.Add($"\"{name}\":{{\"{name}\":{{\"type\":\"mesh\",\"path\":\"arm_B_upper\",\"uvs\":[{string.Join(",", partUV)}],\"triangles\":[{string.Join(",", triangles)}],\"vertices\":[{string.Join(",", partVertices)}],\"hull\":0,\"width\":{F(o.width)},\"height\":{F(o.height)}}}}}");
						string partSlot = $"{{\"name\":\"{name}\",\"bone\":\"{owner}\",\"attachment\":\"{name}\"}}";
						// 캡은 몸통 바로 뒤 슬롯(몸통 위에 그림)이라 위팔이 몸통 뒤로 가도 몸통이 캡 삼각형을 가리지 않음.
						if (name == "shoulder_B") slots.Insert(SlotIndex("torso") + 1, partSlot);
						else slots.Add(partSlot);
					}
					// 캡이 가슴 웨이트로 바뀌어 최대 웨이트 본이 chest가 될 수 있으므로 소매 슬롯 본은 위팔로 고정.
					AddPart("arm_B_upper", "arm_B_upper", armTriangles);
					AddPart("shoulder_B", "shoulder_B", capTriangles);
					continue;
				}
				atts.Add($"\"{slot}\":{{\"{slot}\":{{\"type\":\"mesh\",\"uvs\":[{uvJ}],\"triangles\":[{string.Join(",", ind)}],\"vertices\":[{vJ}],\"hull\":0,\"width\":{F(o.width)},\"height\":{F(o.height)}}}}}");
			} else { // 무기: region attachment, 스킨 교체 대상
				bone = "socket_weapon";
				var lp = sr.transform.localPosition * U; float sc = sr.transform.localScale.x * U / sp.pixelsPerUnit;
				weapon = $"\"{slot}\":{{\"weapon\":{{\"path\":\"weapon_back\",\"x\":{F(lp.x)},\"y\":{F(lp.y)},\"scaleX\":{F(sc * sp.rect.width / o.width)},\"scaleY\":{F(sc * sp.rect.height / o.height)},\"width\":{F(o.width)},\"height\":{F(o.height)}}}}}";
			}
			slots.Add($"{{\"name\":\"{slot}\",\"bone\":\"{bone}\",\"attachment\":\"{(slot == "weapon_back" ? "weapon" : slot)}\"}}");
		}
		slots.Add("{\"name\":\"weapon_front\",\"bone\":\"socket_weapon\"}"); // 공격 시 앞 레이어용 (attachment 키로 전환)
		// run Draw Order(PlayerNewSpineAnims)의 칼팔 4슬롯 -3 오프셋은 몸통·캡 다음 1슬롯 뒤에 연속 배치된 순서를 가정. 순서가 바뀌면 파일을 쓰기 전에 중단.
		int torsoSlot = SlotIndex("torso");
		if (torsoSlot < 0 || SlotIndex("shoulder_B") != torsoSlot + 1 || SlotIndex("arm_B_lower") != torsoSlot + 3 || SlotIndex("weapon_back") != torsoSlot + 4
			|| SlotIndex("hand_B") != torsoSlot + 5 || SlotIndex("arm_B_upper") != torsoSlot + 6)
			throw new InvalidOperationException("run Draw Order 오프셋(-3) 가정과 슬롯 순서가 다릅니다.");

		Directory.CreateDirectory(OutDir);
		WriteAtlas(crops, names);
		var cons = "[{\"type\":\"ik\",\"name\":\"ik_leg_B\",\"bones\":[\"leg_B_thigh\",\"leg_B_shin\"],\"target\":\"ik_foot_B\",\"bendPositive\":true,\"softness\":1}," +
			"{\"type\":\"ik\",\"name\":\"ik_leg_F\",\"bones\":[\"leg_F_thigh\",\"leg_F_shin\"],\"target\":\"ik_foot_F\",\"bendPositive\":true,\"softness\":1}]";
		var json = "{\"skeleton\":{\"hash\":\"" + DateTime.Now.Ticks + "\",\"spine\":\"4.3.00\",\"x\":-70,\"y\":-2,\"width\":140,\"height\":250,\"fps\":60},\n" +
			"\"bones\":[\n" + string.Join(",\n", bj) + "],\n\"slots\":[\n" + string.Join(",\n", slots) + "],\n\"constraints\":" + cons + ",\n" +
			"\"skins\":[{\"name\":\"default\",\"attachments\":{\n" + string.Join(",\n", atts) + "}},\n{\"name\":\"weapon/sword\",\"attachments\":{" + weapon + "}}],\n" +
			"\"events\":{\"footstep\":{},\"hit_open\":{},\"hit_close\":{}},\n\"animations\":" + PlayerNewSpineAnims.Build(ankle, arm) + "}";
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
