using System;
using System.Collections.Generic;
using HumanGhost.Gameplay;

// 키 재설정(2026-12-01) 검사입니다. 기본 A안, 충돌·금지 거부, 저장 파일 검증, 즉시 저장·적용과 실패 복구를 확인합니다.
internal static class KeyBindingChecks
{
    public static void Run(Action<bool, string> check)
    {
        var defaults = new KeyBindings();
        check(defaults.IsDefault && defaults.Read(KeyAction.MoveUp) == "upArrow" && defaults.Read(KeyAction.Jump) == "z" && defaults.Read(KeyAction.Attack) == "x"
            && defaults.Read(KeyAction.Roll) == "c" && defaults.Read(KeyAction.Parry) == "leftShift" && defaults.Read(KeyAction.Skill) == "d"
            && defaults.Read(KeyAction.Herb) == "a" && defaults.Read(KeyAction.Interact) == "f", "기본 키는 기존 A안");

        var edited = defaults.Clone();
        check(edited.TrySet(KeyAction.Jump, "SPACE", out _) == KeyBindResult.Changed && edited.Read(KeyAction.Jump) == "space", "지원 키는 표준 이름으로 변경");
        check(defaults.Read(KeyAction.Jump) == "z" && !defaults.SameAs(edited) && !edited.IsDefault, "사본 변경은 원본에 영향 없음");
        check(edited.TrySet(KeyAction.Attack, "space", out KeyAction conflict) == KeyBindResult.Conflict && conflict == KeyAction.Jump
            && edited.Read(KeyAction.Attack) == "x", "다른 행동과 같은 키는 거부하고 이전 키 유지");
        check(edited.TrySet(KeyAction.MoveLeft, "downArrow", out conflict) == KeyBindResult.Conflict && conflict == KeyAction.MoveDown
            && edited.Read(KeyAction.MoveLeft) == "leftArrow", "이동 방향끼리도 충돌 검사");
        check(edited.TrySet(KeyAction.Jump, "space", out _) == KeyBindResult.Unchanged, "같은 행동에 같은 키는 변경 없음");
        foreach (string reserved in new[] { "escape", "enter", "numpadEnter", "f4", "leftMeta", "printScreen" })
            check(edited.TrySet(KeyAction.Skill, reserved, out _) == KeyBindResult.Reserved && edited.Read(KeyAction.Skill) == "d", "고정 키 거부: " + reserved);
        foreach (string unsupported in new[] { null, "", "OEM1", "anyKey", "<Keyboard>/z" })
            check(edited.TrySet(KeyAction.Skill, unsupported, out _) == KeyBindResult.Unsupported && edited.Read(KeyAction.Skill) == "d", "지원하지 않는 키 거부: " + unsupported);
        edited.Reset();
        check(edited.IsDefault && edited.SameAs(defaults), "기본값 복원");

        check(KeyBindings.TryCreate(Entries(defaults), out KeyBindings loaded) && loaded.SameAs(defaults), "올바른 저장 배치 복원");
        var custom = defaults.Clone(); custom.TrySet(KeyAction.MoveUp, "w", out _);
        check(KeyBindings.TryCreate(Entries(custom), out loaded) && loaded.Read(KeyAction.MoveUp) == "w", "사용자 저장 배치 복원");
        List<KeyValuePair<string, string>> Broken(Action<List<KeyValuePair<string, string>>> change) { var list = Entries(defaults); change(list); return list; }
        var invalid = new Dictionary<string, List<KeyValuePair<string, string>>>
        {
            ["null"] = null,
            ["누락"] = Broken(list => list.RemoveAt(0)),
            ["과다"] = Broken(list => list.Add(new KeyValuePair<string, string>("Jump", "q"))),
            ["미지 행동"] = Broken(list => list[0] = new KeyValuePair<string, string>("Dash", "upArrow")),
            ["숫자 행동"] = Broken(list => list[0] = new KeyValuePair<string, string>("0", "upArrow")),
            ["행동 중복"] = Broken(list => list[1] = new KeyValuePair<string, string>("MoveUp", "downArrow")),
            ["키 중복"] = Broken(list => list[4] = new KeyValuePair<string, string>("Jump", "x")),
            ["고정 키"] = Broken(list => list[4] = new KeyValuePair<string, string>("Jump", "escape")),
            ["빈 키"] = Broken(list => list[4] = new KeyValuePair<string, string>("Jump", null)),
        };
        foreach (var pair in invalid)
            check(!KeyBindings.TryCreate(pair.Value, out loaded) && loaded == null, "잘못된 저장 배치는 전체 거부: " + pair.Key);

        // 메뉴: 대기·확정·충돌·Esc 취소·초기화와 즉시 저장·적용
        var saved = new List<KeyBindings>();
        KeyBindings active = defaults.Clone();
        var menu = new KeyBindingMenu(defaults, value => saved.Add(value), value => active = value);
        check(menu.Selected == (int)KeyAction.MoveUp && !menu.Submit() && menu.IsWaiting, "행 결정은 새 키 입력 대기");
        menu.Move(1);
        check(menu.Selected == (int)KeyAction.MoveUp, "대기 중 이동 무시");
        check(!menu.Back() && !menu.IsWaiting && saved.Count == 0, "대기 중 뒤로는 대기만 취소");
        menu.Submit(); menu.Press("w");
        check(!menu.IsWaiting && menu.Current.Read(KeyAction.MoveUp) == "w" && saved.Count == 1 && active.Read(KeyAction.MoveUp) == "w", "새 키는 즉시 저장·적용");
        // 시안 배치: 왼쪽 위·아래·왼쪽·오른쪽·점프·공격·구르기 / 오른쪽 패링·기술·약초·상호작용 / 가운데 아래 기본값으로·뒤로
        menu.Side(1);
        check(menu.Selected == (int)KeyAction.Parry, "왼쪽 첫 행(위)에서 오른쪽 첫 행(패링)으로");
        menu.Submit(); menu.Press("x");
        check(menu.Notice == KeyBindingNotice.Conflict && menu.ConflictAction == KeyAction.Attack && menu.Current.Read(KeyAction.Parry) == "leftShift" && saved.Count == 1,
            "충돌은 저장하지 않고 경고");
        menu.Submit(); menu.Press("enter");
        check(menu.Notice == KeyBindingNotice.Reserved && menu.RejectedKey == "enter" && menu.Current.Read(KeyAction.Parry) == "leftShift", "고정 키 경고");
        menu.Side(1);
        check(menu.Selected == (int)KeyAction.Parry && menu.Notice == KeyBindingNotice.Reserved, "이미 오른쪽 열이면 오른쪽 이동은 변화 없음");
        menu.Move(-1);
        check(menu.Selected == KeyBindingMenu.BackItem && menu.Notice == KeyBindingNotice.None, "열 첫 행에서 위로 가면 뒤로, 이동 시 경고 해제");
        menu.Move(-1);
        check(menu.Selected == KeyBindingMenu.ResetItem, "뒤로 위는 기본값으로");
        menu.Move(-1);
        check(menu.Selected == (int)KeyAction.Interact, "기본값으로 위는 마지막에 있던 열(오른쪽)의 마지막 행");
        menu.Move(1);
        check(menu.Selected == KeyBindingMenu.ResetItem, "열 마지막 행 아래는 기본값으로");
        menu.Side(1); menu.Side(-1);
        check(menu.Selected == KeyBindingMenu.ResetItem, "하단 버튼에서는 좌우로 다른 버튼·열로 가지 않음");
        menu.Move(1);
        check(menu.Selected == KeyBindingMenu.BackItem, "기본값으로 아래는 뒤로");
        menu.Move(1);
        check(menu.Selected == (int)KeyAction.Parry, "뒤로 아래는 마지막 열 첫 행으로 순환");
        menu.Select((int)KeyAction.Roll); menu.Side(1);
        check(menu.Selected == (int)KeyAction.Interact, "긴 왼쪽 열의 아래 행은 오른쪽 열 마지막 행으로");
        menu.Side(-1);
        check(menu.Selected == (int)KeyAction.MoveRight, "오른쪽 넷째 행에서 왼쪽 넷째 행으로");
        menu.Move(1); menu.Move(1); menu.Move(1); menu.Move(1);
        check(menu.Selected == KeyBindingMenu.ResetItem, "왼쪽 열 끝(구르기) 아래는 기본값으로");
        check(!menu.Submit() && menu.Current.IsDefault && active.IsDefault && saved.Count == 2, "기본값으로는 즉시 저장·적용");
        check(!menu.Submit() && saved.Count == 2, "이미 기본값이면 다시 저장하지 않음");
        menu.Move(1);
        check(menu.Submit(), "뒤로는 화면 닫기");

        // 저장 실패: 파일·입력 모두 이전 키 유지
        Exception failed = null;
        active = defaults.Clone();
        var failing = new KeyBindingMenu(defaults, value => throw new InvalidOperationException("키 설정 쓰기 실패 검사"), value => active = value);
        failing.Failed += error => failed = error;
        failing.Submit(); failing.Press("w");
        check(failing.Notice == KeyBindingNotice.SaveFailed && failing.Current.IsDefault && active.IsDefault && failed != null, "저장 실패 시 이전 키 유지와 오류 전달");

        // 적용 실패: 이전 배치를 다시 저장·적용
        var writes = new List<KeyBindings>();
        active = custom.Clone();
        var brokenApply = new KeyBindingMenu(defaults, value => writes.Add(value),
            value => { if (!value.IsDefault) throw new InvalidOperationException("키 적용 실패 검사"); active = value; });
        failed = null;
        brokenApply.Failed += error => failed = error;
        brokenApply.Submit(); brokenApply.Press("w");
        check(brokenApply.Current.IsDefault && active.IsDefault && writes.Count == 2 && writes[1].IsDefault && failed != null, "적용 실패 시 이전 키 복구 저장·적용");

        // 적용 실패 뒤 이전 배치 파일 쓰기까지 실패해도 입력 복구는 따로 시도하고 이중 실패를 함께 보고
        int saveCalls = 0;
        active = custom.Clone(); // 복구 적용이 실제로 실행돼야 기본값으로 바뀝니다.
        var doubleFailure = new KeyBindingMenu(defaults, value => { if (++saveCalls > 1) throw new InvalidOperationException("이전 키 파일 복구 실패 검사"); },
            value => { if (!value.IsDefault) throw new InvalidOperationException("키 적용 실패 검사"); active = value; });
        failed = null;
        doubleFailure.Failed += error => failed = error;
        doubleFailure.Submit(); doubleFailure.Press("w");
        check(saveCalls == 2 && active.IsDefault && doubleFailure.Current.IsDefault && doubleFailure.Notice == KeyBindingNotice.SaveFailed
            && failed?.InnerException is AggregateException both && both.InnerExceptions.Count == 2, "복구 쓰기 실패와 무관하게 이전 입력 복구·이중 실패 보고");

        var source = defaults.Clone();
        var isolated = new KeyBindingMenu(source, value => value.TrySet(KeyAction.Herb, "q", out _), value => value.Reset());
        source.TrySet(KeyAction.Herb, "e", out _);
        isolated.Submit(); isolated.Press("w");
        check(isolated.Current.Read(KeyAction.MoveUp) == "w" && isolated.Current.Read(KeyAction.Herb) == "a", "외부가 전달값을 바꿔도 메뉴 상태 보존");
    }

    private static List<KeyValuePair<string, string>> Entries(KeyBindings bindings)
    {
        var list = new List<KeyValuePair<string, string>>();
        for (int i = 0; i < KeyBindings.ActionCount; i++)
            list.Add(new KeyValuePair<string, string>(((KeyAction)i).ToString(), bindings.Read((KeyAction)i)));
        return list;
    }
}
