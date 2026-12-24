using System;
using System.Collections.Generic;
using HumanGhost.Data.Definitions;

namespace HumanGhost.Gameplay
{
    // 사건 하나에 재생할 연출 행 하나를 고릅니다. 무엇을 고를지는 전부 PresentationCue 데이터(SourceKind·SourceID·조건·Priority·Weight)가 정하고,
    // 이 클래스는 그 값을 정해진 순서로 적용만 합니다(설계 10장 선택 흐름).
    // 순서: SourceKind 같음 → SourceID 같음 또는 행의 SourceID 0 → 조건(0 = 없음) → Priority 최댓값 → Weight 추첨.
    // 메모리: 목록을 두 번 훑고 새 컬렉션을 만들지 않습니다(사건마다 할당 없음).
    public static class PresentationCueSelector
    {
        // conditionMet: ConditionSetID(1 이상)가 참인지 답합니다. null이면 조건이 있는 행은 고르지 않습니다.
        // nextRandom: 0 이상 maxExclusive 미만의 정수를 돌려줍니다. 시험에서는 고정 값을 주입합니다.
        public static PresentationCue Select(IReadOnlyList<PresentationCue> cues, string sourceKind, int sourceId,
            Func<int, bool> conditionMet, Func<int, int> nextRandom)
        {
            if (cues == null) throw new ArgumentNullException(nameof(cues));
            if (string.IsNullOrEmpty(sourceKind)) throw new ArgumentException("사건 종류가 필요합니다.", nameof(sourceKind));
            if (nextRandom == null) throw new ArgumentNullException(nameof(nextRandom));
            // 1차: 후보 중 Priority 최댓값과 그 Priority의 Weight 합을 구합니다.
            bool found = false;
            int priority = 0;
            long totalWeight = 0;
            for (int i = 0; i < cues.Count; i++)
            {
                PresentationCue cue = cues[i];
                if (!IsCandidate(cue, sourceKind, sourceId, conditionMet)) continue;
                if (!found || cue.Priority > priority) { found = true; priority = cue.Priority; totalWeight = 0; }
                if (cue.Priority == priority) totalWeight += cue.Weight;
            }
            if (!found || totalWeight <= 0) return null;
            if (totalWeight > int.MaxValue) throw new InvalidOperationException("같은 Priority 연출 행의 Weight 합이 너무 큽니다.");
            int pick = nextRandom((int)totalWeight);
            if (pick < 0 || pick >= totalWeight) throw new InvalidOperationException("추첨 값이 범위를 벗어났습니다.");
            // 2차: 같은 순서로 다시 훑어 추첨 값이 떨어지는 행을 고릅니다.
            for (int i = 0; i < cues.Count; i++)
            {
                PresentationCue cue = cues[i];
                if (cue.Priority != priority || !IsCandidate(cue, sourceKind, sourceId, conditionMet)) continue;
                if (pick < cue.Weight) return cue;
                pick -= cue.Weight;
            }
            throw new InvalidOperationException("연출 행 추첨이 끝나지 않았습니다.");
        }

        private static bool IsCandidate(PresentationCue cue, string sourceKind, int sourceId, Func<int, bool> conditionMet)
        {
            if (cue == null || cue.Weight <= 0 || !string.Equals(cue.SourceKind, sourceKind, StringComparison.Ordinal)) return false;
            if (cue.SourceID != 0 && cue.SourceID != sourceId) return false;
            if (cue.ConditionSetID == 0) return true;
            return conditionMet != null && conditionMet(cue.ConditionSetID);
        }
    }
}
