using System;

namespace HumanGhost.Gameplay
{
    public enum KeyBindingNotice { None, Conflict, Reserved, Unsupported, SaveFailed }

    // 키 설정 화면 규칙입니다(2026-12-01). 시안대로 왼쪽 열은 이동·전투(점프·공격·구르기), 오른쪽 열은 전투(패링·기술)·아이템(약초·상호작용)입니다.
    // 화면 가운데 아래에 기본값으로·뒤로가 세로로 있습니다. 열 끝에서 아래로 가면 기본값으로→뒤로, 하단 버튼에서는 좌우 이동이 없습니다.
    // 성공한 변경·초기화만 즉시 저장한 뒤 적용합니다. 저장·적용이 실패하면 이전 배치를 유지·복구하고 Failed로 알립니다.
    public sealed class KeyBindingMenu
    {
        public const int ResetItem = KeyBindings.ActionCount;
        public const int BackItem = KeyBindings.ActionCount + 1;
        private static readonly int[][] _columns =
        {
            new[] { (int)KeyAction.MoveUp, (int)KeyAction.MoveDown, (int)KeyAction.MoveLeft, (int)KeyAction.MoveRight, (int)KeyAction.Jump, (int)KeyAction.Attack, (int)KeyAction.Roll },
            new[] { (int)KeyAction.Parry, (int)KeyAction.Skill, (int)KeyAction.Herb, (int)KeyAction.Interact },
        };
        private readonly Action<KeyBindings> _save, _apply;
        // 마지막으로 있던 열입니다. 하단 버튼에서 위아래로 돌아갈 열을 정합니다.
        private int _column;
        public KeyBindings Current { get; private set; }
        public int Selected { get; private set; } = (int)KeyAction.MoveUp;
        public bool IsWaiting { get; private set; }
        public KeyBindingNotice Notice { get; private set; }
        public KeyAction ConflictAction { get; private set; }
        // 거부된 키 이름입니다. 경고 표시에 씁니다.
        public string RejectedKey { get; private set; }
        public event Action Changed;
        public event Action<Exception> Failed;

        public KeyBindingMenu(KeyBindings committed, Action<KeyBindings> save, Action<KeyBindings> apply)
        {
            Current = (committed ?? throw new ArgumentNullException(nameof(committed))).Clone();
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _apply = apply ?? throw new ArgumentNullException(nameof(apply));
        }

        // 위(-1)·아래(1)입니다. 순서: 현재 열 행들 → 기본값으로 → 뒤로 → 현재 열 첫 행(순환).
        public void Move(int direction)
        {
            if (IsWaiting || direction == 0) return;
            int step = Math.Sign(direction);
            int[] column = _columns[_column];
            int row = Array.IndexOf(column, Selected);
            if (row >= 0)
            {
                int next = row + step;
                Selected = next < 0 ? BackItem : next >= column.Length ? ResetItem : column[next];
            }
            else if (Selected == ResetItem) Selected = step > 0 ? BackItem : column[column.Length - 1];
            else Selected = step > 0 ? column[0] : ResetItem;
            Notice = KeyBindingNotice.None;
            Notify();
        }

        // 왼쪽(-1)·오른쪽(1) 열로 같은 줄(짧은 열은 마지막 행)을 선택합니다. 하단 버튼과 이미 그 열이면 그대로 둡니다.
        public void Side(int direction)
        {
            if (IsWaiting || direction == 0) return;
            int row = Array.IndexOf(_columns[_column], Selected);
            int target = direction > 0 ? 1 : 0;
            if (row < 0 || target == _column) return;
            _column = target;
            Selected = _columns[target][Math.Min(row, _columns[target].Length - 1)];
            Notice = KeyBindingNotice.None;
            Notify();
        }

        public void Select(int item)
        {
            if (IsWaiting || item < 0 || item > BackItem || item == Selected) return;
            for (int i = 0; i < _columns.Length; i++)
                if (Array.IndexOf(_columns[i], item) >= 0) _column = i;
            Selected = item;
            Notice = KeyBindingNotice.None;
            Notify();
        }

        // true면 화면을 닫습니다. 행동 행은 새 키 입력 대기로 들어갑니다.
        public bool Submit()
        {
            if (IsWaiting) return false;
            if (Selected == BackItem) return true;
            Notice = KeyBindingNotice.None;
            if (Selected == ResetItem) { if (!Current.IsDefault) Commit(new KeyBindings()); }
            else IsWaiting = true;
            Notify();
            return false;
        }

        // true면 화면을 닫습니다. 입력 대기 중에는 대기만 취소합니다.
        public bool Back()
        {
            if (!IsWaiting) return true;
            IsWaiting = false;
            Notify();
            return false;
        }

        // 입력 대기 중 눌린 키 하나를 확정합니다. 거부되면 경고만 남기고 이전 키를 유지합니다.
        public void Press(string key)
        {
            if (!IsWaiting) return;
            IsWaiting = false;
            KeyBindings next = Current.Clone();
            KeyBindResult result = next.TrySet((KeyAction)Selected, key, out KeyAction conflict);
            ConflictAction = conflict;
            RejectedKey = key;
            Notice = result == KeyBindResult.Conflict ? KeyBindingNotice.Conflict
                : result == KeyBindResult.Reserved ? KeyBindingNotice.Reserved
                : result == KeyBindResult.Unsupported ? KeyBindingNotice.Unsupported : KeyBindingNotice.None;
            if (result == KeyBindResult.Changed) Commit(next);
            Notify();
        }

        private void Commit(KeyBindings next)
        {
            KeyBindings previous = Current;
            try { _save(next.Clone()); }
            catch (Exception error) { Fail(error); return; }
            try
            {
                _apply(next.Clone());
                Current = next;
            }
            catch (Exception error)
            {
                // 파일 복구와 입력 복구를 따로 시도합니다. 파일 쓰기가 실패해도 입력은 이전 키로 되돌립니다.
                var failures = new System.Collections.Generic.List<Exception> { error };
                try { _save(previous.Clone()); } catch (Exception rollback) { failures.Add(rollback); }
                try { _apply(previous.Clone()); } catch (Exception rollback) { failures.Add(rollback); }
                Fail(failures.Count == 1 ? error : new AggregateException("키 적용 실패 뒤 이전 키 복구 일부도 실패했습니다.", failures));
            }
        }

        private void Fail(Exception error)
        {
            Notice = KeyBindingNotice.SaveFailed;
            Failed?.Invoke(new InvalidOperationException("키 설정을 저장하거나 적용하지 못해 이전 키를 유지합니다.", error));
        }

        private void Notify() => Changed?.Invoke();
    }
}
