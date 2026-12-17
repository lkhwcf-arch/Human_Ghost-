// 최초 생성 데이터 정의입니다. 기존 파일은 자동 갱신하지 않으므로 시트 구조 변경 시 함께 수정하세요.
namespace HumanGhost.Data.Definitions
{
    public sealed class PresentationCue
    {
        public int ID { get; }
        public string SourceKind { get; }
        public int SourceID { get; }
        public string VfxKey { get; }
        public PresentationCue(int id, string sourceKind, int sourceID, string vfxKey)
        {
            ID = id;
            SourceKind = sourceKind;
            SourceID = sourceID;
            VfxKey = vfxKey;
        }
    }
}
