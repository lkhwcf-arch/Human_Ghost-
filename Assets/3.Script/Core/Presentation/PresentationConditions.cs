using System;
using System.Collections.Generic;
using HumanGhost.Data.Definitions;

namespace HumanGhost.Gameplay
{
    // 연출 행의 ConditionSetID를 판정합니다. 조건 내용(종류·대상·비교·값·ALL/ANY)은 Rule.xlsx ConditionSet·Condition 데이터가 정합니다.
    // 지금 값을 알려 주는 종류는 readValue가 정합니다. 연출 재생기는 PRESENTATION_SEEN(본 SequenceID 1, 아니면 0)만 답합니다.
    // readValue가 null을 돌려주는 종류는 "아직 판정할 수 없음"으로 보고 그 줄을 거짓으로 둡니다.
    // R4 공통 조건 판정기가 생기면 이 클래스는 그것으로 바꿉니다(연출 구조 문서 9장).
    // 수명: 재생기와 함께 한 번 만들고 함께 버립니다. 묶음별 조건 배열은 생성자에서 한 번 만들고 판정 때는 할당하지 않습니다.
    public sealed class PresentationConditions
    {
        private readonly Dictionary<int, string> _logic = new Dictionary<int, string>();
        private readonly Dictionary<int, Condition[]> _conditions = new Dictionary<int, Condition[]>();
        private readonly Func<string, int, int?> _readValue;

        public PresentationConditions(IReadOnlyList<ConditionSet> sets, IReadOnlyList<Condition> conditions, Func<string, int, int?> readValue)
        {
            if (sets == null) throw new ArgumentNullException(nameof(sets));
            if (conditions == null) throw new ArgumentNullException(nameof(conditions));
            _readValue = readValue ?? throw new ArgumentNullException(nameof(readValue));
            for (int i = 0; i < sets.Count; i++) _logic.Add(sets[i].ID, sets[i].Logic);
            var grouped = new Dictionary<int, List<Condition>>();
            for (int i = 0; i < conditions.Count; i++)
            {
                Condition row = conditions[i];
                if (!grouped.TryGetValue(row.SetID, out List<Condition> list)) grouped.Add(row.SetID, list = new List<Condition>());
                list.Add(row);
            }
            foreach (KeyValuePair<int, List<Condition>> pair in grouped) _conditions.Add(pair.Key, pair.Value.ToArray());
        }

        public bool IsMet(int setId)
        {
            if (setId == 0) return true;
            if (!_logic.TryGetValue(setId, out string logic)) throw new KeyNotFoundException("ConditionSet에 없는 번호입니다: " + setId);
            // 줄이 없는 묶음은 배포 검사가 막습니다. 남아 있어도 참으로 두지 않습니다.
            if (!_conditions.TryGetValue(setId, out Condition[] rows)) return false;
            bool any = logic == "ANY";
            for (int i = 0; i < rows.Length; i++)
            {
                bool met = IsMet(rows[i]);
                if (any && met) return true;
                if (!any && !met) return false;
            }
            return !any;
        }

        private bool IsMet(Condition row)
        {
            int? current = _readValue(row.Type, row.TargetID);
            if (!current.HasValue) return false;
            switch (row.Compare)
            {
                case "GE": return current.Value >= row.Value;
                case "LE": return current.Value <= row.Value;
                case "EQ": return current.Value == row.Value;
                case "GT": return current.Value > row.Value;
                case "LT": return current.Value < row.Value;
                default: throw new InvalidOperationException("알 수 없는 Compare 값입니다: " + row.Compare);
            }
        }
    }
}
