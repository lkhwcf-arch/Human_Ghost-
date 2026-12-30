using System;
using System.Collections.Generic;
using HumanGhost.Data.Definitions;
using HumanGhost.Gameplay.Adapters;

namespace HumanGhost.Gameplay.Preview
{
    // 전투 타격감(HitFeedback 표, 12/30 코드 상수에서 이전)을 Key로 찾아 멈춤·느려짐·화면 흔들림을 재생합니다.
    // 조립자가 데이터 준비 뒤 한 번 만들고 전투 표시 객체들이 빌려 씁니다. 표는 읽기만 하고 코어 상태는 바꾸지 않습니다.
    internal sealed class HitFeedbackSet
    {
        // 호출용 키입니다. 시트의 Key AllowedValues와 같은 목록이며 하나라도 빠지면 만들 때 실패합니다.
        public const string EnemyHit = "ENEMY_HIT", EnemyCrit = "ENEMY_CRIT", Execute = "EXECUTE", PlayerHit = "PLAYER_HIT",
            PlayerHitBoss = "PLAYER_HIT_BOSS", PlayerKnockdown = "PLAYER_KNOCKDOWN", Parry = "PARRY", BossSlam = "BOSS_SLAM";
        private static readonly string[] _keys = { EnemyHit, EnemyCrit, Execute, PlayerHit, PlayerHitBoss, PlayerKnockdown, Parry, BossSlam };
        private readonly Dictionary<string, HitFeedback> _rows = new Dictionary<string, HitFeedback>(StringComparer.Ordinal);
        // [정수화 미적용 이유] 흔들림 세기(tile_x100)를 카메라 Shake(Unity 월드 거리)로 넘기는 표시 경계 배율입니다. 판정·상태에 쓰지 않습니다.
        private readonly float _worldUnitsPerTile;

        public HitFeedbackSet(IEnumerable<HitFeedback> rows, float worldUnitsPerTile)
        {
            if (rows == null) throw new ArgumentNullException(nameof(rows));
            if (worldUnitsPerTile <= 0f) throw new ArgumentOutOfRangeException(nameof(worldUnitsPerTile));
            _worldUnitsPerTile = worldUnitsPerTile;
            foreach (HitFeedback row in rows) _rows.Add(row.Key, row);
            foreach (string key in _keys)
                if (!_rows.ContainsKey(key)) throw new InvalidOperationException($"HitFeedback 표에 {key} 행이 필요합니다.");
        }

        // 맞은 적이 번쩍이는 시간(ms)입니다.
        public int FlashMilliseconds(string key) => _rows[key].FlashMs;

        // SlowTime이 있으면 멈춘 뒤 느려지고, 없으면 멈춤만 합니다. 속도·카메라가 없으면 그 효과만 건너뜁니다.
        public void Play(string key, GameSpeedController speed, PreviewFollowCamera camera)
        {
            HitFeedback row = _rows[key];
            if (speed != null)
            {
                if (row.SlowTime > 0) speed.State.Critical(row.HitStop, row.SlowTime, row.SlowRate);
                else if (row.HitStop > 0) speed.State.HitStop(row.HitStop);
            }
            if (camera != null && row.ShakeMs > 0)
                camera.Shake(SpatialRuntime.ToWorld(IntegerPosition.FromData(row.ShakeStrength), _worldUnitsPerTile), row.ShakeMs);
        }
    }
}
