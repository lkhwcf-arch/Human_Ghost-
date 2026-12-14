// PlayerNew 애니메이션 키 생성 (idle / run). 값은 setup 대비 오프셋(도, Spine 단위).
// 캐릭터는 화면 왼쪽(-x)을 바라봄. +회전 = 반시계 = 앞으로 숙임.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

public static class PlayerNewSpineAnims {
	const float RunT = 0.6f, IdleT = 1.6f;
	// 발 궤적(위상, x, y, 발 회전): 접지 -> 지지 -> 차기 -> 뒤로 들림 -> 무릎 끌어올림 -> 뻗기
	static readonly float[][] Leg = {
		new[]{0.00f,-30,14,-12}, new[]{0.15f,0,13,0}, new[]{0.30f,28,18,30}, new[]{0.45f,30,44,70},
		new[]{0.60f,2,50,35}, new[]{0.80f,-30,34,-5}, new[]{0.92f,-34,20,-12}, new[]{1.00f,-30,14,-12}};
	static readonly float[][] Hip = { new[]{0f,-12}, new[]{0.3f,-16}, new[]{0.6f,-9}, new[]{0.8f,-6}, new[]{1f,-12} };

	static string F(float v) => Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture);

	public static string Build(Dictionary<string, Vector2> ankle) {
		var run = new Tl(); var idle = new Tl();
		var baseX = new Dictionary<string, float> { { "B", -6 }, { "F", 6 } };
		var off = new Dictionary<string, float> { { "F", 0f }, { "B", 0.5f } };
		for (int i = 0; i <= 12; i++) {
			float t = i * 0.05f, ph = t / RunT, s1 = Mathf.Sin(2 * Mathf.PI * ph), c1 = Mathf.Cos(2 * Mathf.PI * ph), w = 4 * Mathf.PI * ph;
			foreach (var side in new[] { "B", "F" }) {
				var v = Per(Leg, ph + off[side]);
				run.T("ik_foot_" + side, t, v[0] + baseX[side] - ankle[side].x, v[1] - ankle[side].y);
				run.R("foot_" + side, t, v[2]);
			}
			run.T("hip", t, -3, Per(Hip, (ph % 0.5f) / 0.5f)[0]);
			run.R("hip", t, 2 * s1);
			run.R("torso", t, 22 + 2 * Mathf.Sin(w));
			run.R("chest", t, 4 + 3 * s1);
			run.R("neck", t, -8);
			run.R("head", t, -12 - 1.5f * Mathf.Sin(w));
			run.R("arm_F_upper", t, 35 * c1);
			run.R("arm_F_lower", t, -50 + 10 * c1);
			run.R("hand_F", t, 10 * c1);
			run.R("arm_B_upper", t, -35 - 8 * c1);
			run.R("arm_B_lower", t, -25 - 5 * c1);
			run.R("hand_B", t, 27 + 4 * c1);
			// 2차 모션: 물리 없이 작은 키만
			run.R("cape_1", t, 4 + 1 * Mathf.Sin(w));
			run.R("cape_2", t, 3 + 1.5f * Mathf.Sin(w - 1f));
			run.R("bandana", t, 2 + 1.5f * Mathf.Sin(w - 0.6f));
		}
		for (int i = 0; i <= 16; i++) {
			float t = i * 0.1f, a = 2 * Mathf.PI * t / IdleT, s = Mathf.Sin(a), b = (1 - Mathf.Cos(a)) / 2;
			idle.T("hip", t, 0, -1.8f * b);
			idle.R("torso", t, 1.2f * s); idle.R("chest", t, -1f * b); idle.R("neck", t, -0.6f * s); idle.R("head", t, 0.8f * b);
			idle.R("arm_F_upper", t, 2 * b); idle.R("arm_F_lower", t, -2 * b);
			idle.R("arm_B_upper", t, -1.5f * b); idle.R("arm_B_lower", t, 1.5f * b);
			idle.R("cape_1", t, 0.8f * Mathf.Sin(a - 0.5f)); idle.R("cape_2", t, 1.5f * Mathf.Sin(a - 1.2f));
			idle.R("bandana", t, 2f * Mathf.Sin(a - 0.8f));
		}
		foreach (var side in new[] { "B", "F" }) { idle.T("ik_foot_" + side, 0, 0, 0); idle.R("foot_" + side, 0, 0); }
		return "{\"idle\":{\"bones\":" + idle + "},\"run\":{\"bones\":" + run +
			",\"events\":[{\"time\":0,\"name\":\"footstep\",\"int\":1},{\"time\":0.3,\"name\":\"footstep\",\"int\":0}]}}";
	}

	// 주기 Catmull-Rom 보간 (keys[0] == keys[last])
	static float[] Per(float[][] k, float p) {
		int n = k.Length - 1; p = ((p % 1f) + 1f) % 1f;
		int i = 0; while (i < n - 1 && p > k[i + 1][0]) i++;
		float[] p0 = k[i], p1 = k[i + 1], pm = i > 0 ? k[i - 1] : k[n - 1], pn = i + 2 <= n ? k[i + 2] : k[1];
		float u = (p - p0[0]) / (p1[0] - p0[0]);
		var o = new float[p0.Length - 1];
		for (int j = 1; j < p0.Length; j++) {
			float a = pm[j], b = p0[j], c = p1[j], d = pn[j];
			o[j - 1] = 0.5f * (2 * b + (-a + c) * u + (2 * a - 5 * b + 4 * c - d) * u * u + (-a + 3 * b - 3 * c + d) * u * u * u);
		}
		return o;
	}

	class Tl {
		readonly Dictionary<string, Dictionary<string, List<string>>> b = new();
		void Add(string bone, string tl, string key) {
			if (!b.TryGetValue(bone, out var m)) b[bone] = m = new();
			if (!m.TryGetValue(tl, out var l)) m[tl] = l = new();
			l.Add(key);
		}
		public void R(string bone, float t, float v) => Add(bone, "rotate", $"{{\"time\":{F(t)},\"value\":{F(v)}}}");
		public void T(string bone, float t, float x, float y) => Add(bone, "translate", $"{{\"time\":{F(t)},\"x\":{F(x)},\"y\":{F(y)}}}");
		public override string ToString() {
			var sb = new StringBuilder("{"); bool fb = true;
			foreach (var bone in b) {
				if (!fb) sb.Append(','); fb = false; sb.Append($"\"{bone.Key}\":{{"); bool ft = true;
				foreach (var tl in bone.Value) { if (!ft) sb.Append(','); ft = false; sb.Append($"\"{tl.Key}\":[{string.Join(",", tl.Value)}]"); }
				sb.Append('}');
			}
			return sb.Append('}').ToString();
		}
	}
}
