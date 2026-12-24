using System;
using System.Collections.Generic;
using HumanGhost.Data.Definitions;
using HumanGhost.Gameplay;

// 연출 재생기의 코어 계산(행 선택·조건·시간표 세기)을 확인합니다. Unity 화면·카메라는 확인하지 않습니다.
internal static class PresentationChecks
{
    public static void Run(Action<bool, string> check)
    {
        CheckSelection(check);
        CheckConditions(check);
        CheckTimeline(check);
    }

    private static PresentationCue Cue(int id, string kind, int source, int condition, int priority, int weight)
        => new PresentationCue(id, kind, source, condition, 0, 0, 0, 0, 0, priority, weight, "OVERLAY");

    private static void CheckSelection(Action<bool, string> check)
    {
        var cues = new[]
        {
            Cue(1, "UNIT_DEFEATED", 0, 0, 1, 3), Cue(2, "UNIT_DEFEATED", 0, 0, 1, 1),
            Cue(3, "BOSS_ENCOUNTER_STARTED", 1006, 0, 10, 1), Cue(4, "BOSS_ENCOUNTER_STARTED", 1006, 9, 20, 1),
            Cue(5, "BOSS_ENCOUNTER_STARTED", 2000, 0, 99, 1), Cue(6, "GATE_OPENED", 0, 0, 1, 0)
        };
        PresentationCue Pick(string kind, int source, int random, Func<int, bool> condition = null)
            => PresentationCueSelector.Select(cues, kind, source, condition, total => random);
        check(Pick("UNIT_DEFEATED", 3001, 0).ID == 1 && Pick("UNIT_DEFEATED", 3001, 2).ID == 1 && Pick("UNIT_DEFEATED", 3001, 3).ID == 2,
            "Weight 3:1 추첨 경계(0~2 → 첫 행, 3 → 둘째 행)");
        int seenTotal = 0;
        PresentationCueSelector.Select(cues, "UNIT_DEFEATED", 1, null, total => { seenTotal = total; return 0; });
        check(seenTotal == 4, "추첨 범위는 같은 Priority Weight 합");
        check(Pick("BOSS_ENCOUNTER_STARTED", 1006, 0).ID == 3, "조건 판정이 없으면 조건 있는 행 제외");
        check(Pick("BOSS_ENCOUNTER_STARTED", 1006, 0, set => set == 9).ID == 4, "조건이 참이면 Priority 높은 행");
        check(Pick("BOSS_ENCOUNTER_STARTED", 1006, 0, set => false).ID == 3, "조건이 거짓이면 낮은 Priority 행");
        check(Pick("BOSS_ENCOUNTER_STARTED", 3001, 0) == null, "SourceID가 다르면 후보 없음");
        check(Pick("GATE_OPENED", 0, 0) == null, "Weight 0 행은 고르지 않음");
        check(Pick("PLAYER_DIED", 0, 0) == null, "행이 없는 사건은 재생 안 함");
        bool rejected = false;
        try { PresentationCueSelector.Select(cues, "UNIT_DEFEATED", 1, null, total => total); }
        catch (InvalidOperationException) { rejected = true; }
        check(rejected, "추첨 값 범위 밖 거부");
    }

    private static void CheckConditions(Action<bool, string> check)
    {
        var sets = new[] { new ConditionSet(61001, "ALL"), new ConditionSet(61002, "ANY"), new ConditionSet(61003, "ALL") };
        var rows = new[]
        {
            new Condition(62001, 61001, "PRESENTATION_SEEN", 50003, "GE", 1),
            new Condition(62002, 61002, "PRESENTATION_SEEN", 50001, "GE", 1), new Condition(62003, 61002, "PRESENTATION_SEEN", 50003, "GE", 1),
            new Condition(62004, 61003, "UNKNOWN_KIND", 1, "GE", 0)
        };
        var seen = new HashSet<int>();
        var conditions = new PresentationConditions(sets, rows,
            (type, target) => type == "PRESENTATION_SEEN" ? seen.Contains(target) ? 1 : 0 : (int?)null);
        check(conditions.IsMet(0), "조건 0은 항상 참");
        check(!conditions.IsMet(61001) && !conditions.IsMet(61002), "본 연출이 없으면 거짓");
        seen.Add(50003);
        check(conditions.IsMet(61001) && conditions.IsMet(61002), "본 SequenceID로 ALL·ANY 참");
        check(!conditions.IsMet(61003), "판정할 수 없는 종류는 거짓");
        bool missing = false;
        try { conditions.IsMet(61999); } catch (KeyNotFoundException) { missing = true; }
        check(missing, "없는 조건 묶음은 오류");
    }

    private static PresentationTrack Interval(int start, int inMs, int hold, int outMs, string ease = null)
        => new PresentationTrack("Screen", "Tint", start, inMs, hold, outMs, 0, null, null, null, ease, null, false, 0, 0, 0, 0, 0, 1, 56001, 0, 0, 0, 0);

    private static PresentationTrack Duration(int start, int duration)
        => new PresentationTrack("Screen", "Flash", start, 0, 0, 0, duration, null, null, null, null, null, false, 0, 0, 0, 0, 0, 1, 56001, 0, 0, 0, 0);

    private static void CheckTimeline(Action<bool, string> check)
    {
        PresentationTrack tint = Interval(100, 200, 300, 400);
        check(PresentationTimeline.End(tint) == 1000, "트랙 끝 = 시작 + 들어옴 + 유지 + 나감");
        check(PresentationTimeline.Envelope(tint, 99) == 0 && PresentationTimeline.Envelope(tint, 100) == 0
            && PresentationTimeline.Envelope(tint, 200) == 5000 && PresentationTimeline.Envelope(tint, 300) == 10000,
            "들어오는 구간 0→10000");
        check(PresentationTimeline.Envelope(tint, 599) == 10000 && PresentationTimeline.Envelope(tint, 800) == 5000
            && PresentationTimeline.Envelope(tint, 1000) == 0, "유지 뒤 나가는 구간 10000→0, 끝에서 0");
        check(PresentationTimeline.Envelope(Interval(0, 0, 100, 0), 0) == 10000, "들어옴 0ms면 시작부터 최대");
        PresentationTrack flash = Duration(50, 100);
        check(PresentationTimeline.Decay(flash, 50) == 10000 && PresentationTimeline.Decay(flash, 100) == 5000
            && PresentationTimeline.Decay(flash, 150) == 0 && PresentationTimeline.Decay(flash, 49) == 0, "번쩍 세기는 길이 동안 줄어듦");
        check(PresentationTimeline.StartsWithin(Duration(0, 1), -1, 0) && !PresentationTimeline.StartsWithin(Duration(0, 1), 0, 16),
            "시작 0ms 트랙은 첫 프레임에 한 번만");
        check(PresentationTimeline.StartsWithin(flash, 49, 50) && !PresentationTimeline.StartsWithin(flash, 50, 66), "큰 프레임 간격에도 한 번만 시작");
        var sequence = new PresentationSequence(50001, false, new[] { tint, flash });
        check(PresentationTimeline.Length(sequence) == 1000, "전체 길이는 트랙 끝 최댓값");
        check(PresentationTimeline.Ease(5000, "In") == 2500 && PresentationTimeline.Ease(5000, "Out") == 7500
            && PresentationTimeline.Ease(5000, "InOut") == 5000 && PresentationTimeline.Ease(10000, "InOut") == 10000
            && PresentationTimeline.Ease(0, "InOut") == 0 && PresentationTimeline.Ease(2500, null) == 2500, "Ease 정수 계산");
        check(PresentationTimeline.Blend(10000, 15000, 5000) == 12500 && PresentationTimeline.Blend(10000, 8000, 10000) == 8000
            && PresentationTimeline.Scale(255, 4000) == 102, "배율 보간과 세기 곱");
        bool badEase = false;
        try { PresentationTimeline.Ease(100, "Bounce"); } catch (ArgumentException) { badEase = true; }
        check(badEase, "모르는 Ease 거부");
    }
}
