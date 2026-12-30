// 최초 생성 데이터 정의입니다. 기존 파일은 자동 갱신하지 않으므로 시트 구조 변경 시 함께 수정하세요.
namespace HumanGhost.Data.Definitions
{
    public sealed class HitFeedback
    {
        public int ID { get; }
        public string Key { get; }
        public int HitStop { get; }
        public int SlowTime { get; }
        public int SlowRate { get; }
        public int ShakeStrength { get; }
        public int ShakeMs { get; }
        public int FlashMs { get; }
        public HitFeedback(int id, string key, int hitStop, int slowTime, int slowRate, int shakeStrength, int shakeMs, int flashMs)
        {
            ID = id;
            Key = key;
            HitStop = hitStop;
            SlowTime = slowTime;
            SlowRate = slowRate;
            ShakeStrength = shakeStrength;
            ShakeMs = shakeMs;
            FlashMs = flashMs;
        }
    }
}
