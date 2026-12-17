// 최초 생성 데이터 정의입니다. 기존 파일은 자동 갱신하지 않으므로 시트 구조 변경 시 함께 수정하세요.
namespace HumanGhost.Data.Definitions
{
    public sealed class ResourceStep
    {
        public int ID { get; }
        public int Step { get; }
        public int MinValue { get; }
        public bool Reversible { get; }
        public ResourceStep(int id, int step, int minValue, bool reversible)
        {
            ID = id;
            Step = step;
            MinValue = minValue;
            Reversible = reversible;
        }
    }
}
