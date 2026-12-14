// PlayerNew 애니메이션 키 생성 (idle / run). 값은 setup 대비 오프셋(도, Spine 단위).
// 캐릭터는 화면 왼쪽(-x)을 바라봄. +회전 = 반시계 = 앞으로 숙임.
// run: 스프라이트의 8포즈 리듬에 맞춰 전신 연결. 팔은 실제 관절각으로 지정.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

public static class PlayerNewSpineAnims {
	const float RunT = 0.8f, RunStep = 1f / 30f, IdleT = 1.6f; // 예전 스프라이트와 같은 0.8초(8포즈 x 0.1초)
	private const int _lowerBodyBack = 3; // run 하체(골반+발 IK)를 진행 반대(+x)로 미는 양(Spine 단위)

	// ── RUN: 키 포즈 8장(0.1s 간격) 기반. 이전 스프라이트 달리기 + 메트로배니아 주인공식 런 사이클.
	// 예전 스프라이트(Player_Run, 8프레임 x 0.1초)에서 측정한 한쪽 다리 궤적(x, 발목높이, 발회전).
	// 포즈 0 = 이 다리 접지(스프라이트 f4). 반대 다리는 4포즈 뒤.
	// 무릎 굽힘 완화: 체공 발 높이와 보폭만 소폭 축소(발회전 유지).
	static readonly float[][] LegPose = {
		new[]{-42f,14,-10}, // 0 접지: 앞으로 멀리 디딤
		new[]{ -6f,13,  0}, // 1 다운: 발이 몸 밑
		new[]{ 33f,16, 30}, // 2 밀기: 뒤에서 땅을 밂
		new[]{ 51f,29, 70}, // 3 이륙: 골반 이동에 맞춰 뒤쪽 회수 폭 축소
		new[]{ 48f,37, 95}, // 4 차올림: 과한 무릎 접힘을 줄이도록 발 높이 제한
		new[]{ 24f,26, 60}, // 5 회수
		new[]{ -4f,22, 25}, // 6 무릎 드라이브
		new[]{-31f,20,  0}, // 7 뻗기
	};
	// 반주기 몸통(골반Y, 상체숙임, 머리). 골반 반동에 연결하되 숙임 변화는 작게, 시선은 반대로 보정.
	static readonly float[][] BodyPose = {
		new[]{-14f,15,-8},  // 접지: 골반 연결을 3단위 올려 다리 압축 완화
		new[]{-17f,18,-10}, // 다운
		new[]{-16f,17,-9.5f}, // 밀기
		new[]{-12f,16,-8.5f}, // 체공
	};
	// 공통 팔 포즈: 위팔 스윙·실제 팔꿈치 굽힘·손목. 뒤로 갈 때 펴고, 앞으로 올 때 굽힘.
	static readonly float[][] ArmPose = {
		new[]{ 30f,-30, 1}, new[]{ 18f,-38, 0}, new[]{ -4f,-52,-1}, new[]{-24f,-65,-2},
		new[]{-32f,-72,-2}, new[]{-20f,-64,-1}, new[]{  2f,-50, 0}, new[]{ 24f,-36, 1}
	};
	// 가슴 비틀림용(1 = 앞팔 뒤)
	static readonly float[] Swing = { 1f, 0.7f, 0f, -0.7f, -1f, -0.7f, 0f, 0.7f };

	static string F(float v) => Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture);

	public static string Build(Dictionary<string, Vector2> ankle, Dictionary<string, Vector2> arm) {
		var run = new Tl(); var idle = new Tl();
		var baseX = new Dictionary<string, float> { { "B", -6 }, { "F", 6 } };
		var poseOff = new Dictionary<string, int> { { "F", 0 }, { "B", 4 } };
		int steps = Mathf.RoundToInt(RunT / RunStep);
		float t = 0, chestAngle = 0;
		void Arm(string side, float pk) {
			// 팔꿈치를 고정한 채 손만 흔들지 않도록 어깨와 팔꿈치가 같은 포즈표를 공유.
			var v = Loop(ArmPose, pk);
			if (side == "B") { // 칼 소켓이 붙은 오른팔: 스윙 추가 15% 축소(0.75→0.6375), 전완은 낮은 운반 자세 유지.
				v[0] = 6 + (v[0] + 1) * 0.6375f;
				v[1] = -39.2f + (v[1] + 51) * 0.65f; // 왼팔과 같은 포즈표 위상으로 팔꿈치가 상완을 따라감(굽힘 약 25.55°~52.85°).
				v[2] *= 0.5f;
			} else { // 앞팔: 스윙·팔꿈치 굽힘 15% 축소(평균 기준), 손목 유지.
				v[0] = -1 + (v[0] + 1) * 0.85f;
				v[1] = -51 + (v[1] + 51) * 0.85f;
			}
			var upper = arm["arm_" + side + "_lower"];
			var lower = arm["hand_" + side];
			float upperAngle = Mathf.Atan2(upper.y, upper.x) * Mathf.Rad2Deg;
			float lowerAngle = Mathf.Atan2(lower.y, lower.x) * Mathf.Rad2Deg;
			run.R("arm_" + side + "_upper", t, (side == "B" ? 0 : chestAngle) - 90 + v[0] - upperAngle);
			run.R("arm_" + side + "_lower", t, v[1] - Mathf.DeltaAngle(upperAngle, lowerAngle));
			// B: 원본 중립 손목 유지, 손·칼은 전완을 따라감(v[2]는 이미 *.5 → -1~+0.5° 미세 흔들림). 옛 전완 역보정은 팔꿈치 위상 수정 후 손목 43° 꺾임 유발해 제거.
			float wrist = side == "B" ? v[2] : v[2] + lowerAngle + 90;
			run.R("hand_" + side, t, wrist);
		}
		for (int i = 0; i <= steps; i++) {
			t = i * RunStep; float ph = (i % steps) / (float)steps, k = ph * 8f;
			foreach (var side in new[] { "B", "F" }) {
				var v = Loop(LegPose, k + poseOff[side]);
				run.T("ik_foot_" + side, t, v[0] + baseX[side] - ankle[side].x + _lowerBodyBack, v[1] - ankle[side].y);
				run.R("foot_" + side, t, v[2]);
			}
			var b = Loop(BodyPose, k % 4f);
			float half = k < 4 ? 1 : -1; // 좌우 반주기 부호
			float a = Loop1(Swing, k);
			run.T("hip", t, -6 + _lowerBodyBack, b[0]); // 하체를 발 IK와 함께 뒤(+x)로 이동.
			float hipAngle = 2f + 0.8f * half * Mathf.Sin(Mathf.PI * (k % 4f) / 4f);
			run.R("hip", t, hipAngle);
			// 골반이 월드 +x로 움직인 만큼 torso를 골반 회전의 역회전 좌표로 되돌려 상체 월드 포즈 유지.
			// 에셋 전용 좌표: 골반 setup 회전 0·shear 없음·scale 1 전제. (0,3)은 기존 허리 높이 보정.
			float hipAngleRad = hipAngle * Mathf.Deg2Rad;
			run.T("torso", t, -_lowerBodyBack * Mathf.Cos(hipAngleRad), 3 + _lowerBodyBack * Mathf.Sin(hipAngleRad));
			run.R("torso", t, b[1]);
			run.R("chest", t, 1.5f * a);
			run.T("shoulder_B", t, -3, 1); // 칼 든 오른팔 전체를 앞쪽 3·위쪽 1단위 이동.
			run.R("neck", t, -8);
			run.R("head", t, b[2]);
			// ctrl_shoulders는 가슴 위치만 상속. 팔에는 몸통 전경사만 명시적으로 연결.
			chestAngle = hipAngle + b[1] + 1.5f * a;
			run.R("shoulder_B", t, chestAngle); // 어깨 본은 가슴 방향 유지, 위팔 스윙은 자식 본에서 분리. 캡 메시는 가슴 웨이트라 이 키의 영향을 받지 않음.
			// 양팔: 공통 포즈와 반주기 차이. 칼을 들 오른팔(B)만 스윙 축소.
			Arm("F", k + poseOff["F"]);
			Arm("B", k + poseOff["B"]);
			float w = 2 * Mathf.PI * k / 4f;        // 망토·두건: 이전 스프라이트처럼 뒤로 수평에 가깝게, 반주기마다 작게 출렁
			run.R("cape_1", t, 12 + 1f * Mathf.Sin(w - 0.6f));
			run.R("cape_2", t, 14 + 1.5f * Mathf.Sin(w - 1.4f));
			run.R("bandana", t, 5 + 1.5f * Mathf.Sin(w - 1f));
		}
		for (int i = 0; i <= 16; i++) {
			float ti = i * 0.1f, a = 2 * Mathf.PI * ti / IdleT, s = Mathf.Sin(a), b = (1 - Mathf.Cos(a)) / 2;
			idle.T("hip", ti, 0, -1.8f * b);
			idle.R("torso", ti, 1.2f * s); idle.R("chest", ti, -1f * b); idle.R("neck", ti, -0.6f * s); idle.R("head", ti, 0.8f * b);
			idle.R("arm_F_upper", ti, 2 * b); idle.R("arm_F_lower", ti, -2 * b);
			idle.R("arm_B_upper", ti, -1.5f * b); idle.R("arm_B_lower", ti, 1.5f * b);
			idle.R("cape_1", ti, 0.8f * Mathf.Sin(a - 0.5f)); idle.R("cape_2", ti, 1.5f * Mathf.Sin(a - 1.2f));
			idle.R("bandana", ti, 2f * Mathf.Sin(a - 0.8f));
		}
		foreach (var side in new[] { "B", "F" }) { idle.T("ik_foot_" + side, 0, 0, 0); idle.R("foot_" + side, 0, 0); }
		return "{\"idle\":{\"bones\":" + idle + "},\"run\":{\"bones\":" + run +
			// 뒤로 가는 반주기에는 위팔까지 함께 몸통 뒤로 보내 소매·팔뚝 레이어 단절 방지.
			// -3: 슬롯 순서 몸통·어깨 캡·1슬롯 다음의 칼팔 4슬롯을 몸통 슬롯 자리로 옮겨 몸통보다 먼저(뒤에) 그림. 캡은 몸통 위에 남음(Builder에서 순서 검사).
			",\"drawOrder\":[{\"time\":0},{\"time\":" + F(RunT * 0.25f) + ",\"offsets\":[{\"slot\":\"arm_B_lower\",\"offset\":-3},{\"slot\":\"weapon_back\",\"offset\":-3},{\"slot\":\"hand_B\",\"offset\":-3},{\"slot\":\"arm_B_upper\",\"offset\":-3}]},{\"time\":" + F(RunT * 0.75f) + "}]" +
			",\"events\":[{\"time\":0,\"name\":\"footstep\",\"int\":1},{\"time\":" + F(RunT / 2) + ",\"name\":\"footstep\",\"int\":0}]}}";
	}

	// 포즈 배열을 순환 Catmull-Rom으로 보간 (k = 포즈 인덱스, 실수)
	static float[] Loop(float[][] p, float k) {
		int n = p.Length; k = ((k % n) + n) % n; int i = (int)k; float u = k - i;
		float[] a = p[(i - 1 + n) % n], b = p[i], c = p[(i + 1) % n], d = p[(i + 2) % n];
		var o = new float[b.Length];
		for (int j = 0; j < b.Length; j++)
			o[j] = 0.5f * (2 * b[j] + (-a[j] + c[j]) * u + (2 * a[j] - 5 * b[j] + 4 * c[j] - d[j]) * u * u + (-a[j] + 3 * b[j] - 3 * c[j] + d[j]) * u * u * u);
		return o;
	}
	static float Loop1(float[] p, float k) { var q = new float[p.Length][]; for (int i = 0; i < p.Length; i++) q[i] = new[] { p[i] }; return Loop(q, k)[0]; }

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
