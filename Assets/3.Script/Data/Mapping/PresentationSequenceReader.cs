using System.Linq;
using HumanGhost.Data.Definitions;
using Newtonsoft.Json.Linq;

namespace HumanGhost.Data.Mapping
{
    // 배포 전에 검사된 연출 시간표 JSON을 정의로 변환합니다. 값 범위·참조는 다시 검사하지 않고 형 변환만 합니다.
    // 수명: 로딩 계획이 초기화 중에 한 번 만들어 쓰고 버립니다. 파싱한 JObject는 Read 호출 안에서만 쓰고 남기지 않습니다.
    public class PresentationSequenceReader
    {
        public PresentationSequence Read(string text)
        {
            var root = JObject.Parse(text);
            return new PresentationSequence(JsonValue.Read<int>(root, "SequenceID"), JsonValue.Read<bool>(root, "CanSkip"),
                root["Tracks"].Select(ReadTrack));
        }

        private static PresentationTrack ReadTrack(JToken row) => new PresentationTrack(
            Word(row, "Type"), Word(row, "Action"), JsonValue.Read<int>(row, "StartMs"),
            Number(row, "InMs"), Number(row, "HoldMs"), Number(row, "OutMs"), Number(row, "DurationMs"),
            Word(row, "Target"), Word(row, "TargetA"), Word(row, "TargetB"), Word(row, "Ease"), Word(row, "Direction"),
            row["Follow"] != null && JsonValue.Read<bool>(row, "Follow"),
            Number(row, "Scale"), Number(row, "MinScale"), Number(row, "MaxScale"), Number(row, "PaddingUnits"),
            Number(row, "Size"), Number(row, "Strength"), Number(row, "ColorID"), Number(row, "MaskID"),
            Number(row, "VfxID"), Number(row, "SoundID"), Number(row, "TextID"));

        // 트랙 종류마다 쓰는 칸이 다르므로, 그 종류에 없는 칸은 0으로 둡니다.
        private static int Number(JToken row, string name) => row[name] == null ? 0 : JsonValue.Read<int>(row, name);

        // 문자 칸은 배포 검사가 정한 몇 개의 낱말(Camera·Shake·Source 등)뿐이라, 트랙마다 같은 문자열을 새로 두지 않고 하나를 함께 씁니다.
        // 그 종류에 없는 칸은 null입니다.
        private static string Word(JToken row, string name) => row[name] == null ? null : string.Intern(JsonValue.Read<string>(row, name));
    }
}
