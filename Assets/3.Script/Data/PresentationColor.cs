// 최초 생성 데이터 정의입니다. 기존 파일은 자동 갱신하지 않으므로 시트 구조 변경 시 함께 수정하세요.
namespace HumanGhost.Data.Definitions
{
    public sealed class PresentationColor
    {
        public int ID { get; }
        public int R { get; }
        public int G { get; }
        public int B { get; }
        public int A { get; }
        public PresentationColor(int id, int r, int g, int b, int a)
        {
            ID = id;
            R = r;
            G = g;
            B = b;
            A = a;
        }
    }
}
