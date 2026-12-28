using System;
using System.Collections.Generic;
using HumanGhost.Data.Definitions;
using HumanGhost.Data.Storage;
using HumanGhost.Gameplay.Presentation;
using UnityEngine;

namespace HumanGhost.Gameplay.Adapters
{
    // 타이틀에서 저장 칸 하나를 고르는 창입니다(이어하기, 새 게임을 저장할 칸). 여기서 고른 칸이 자동 저장의 기준이 됩니다.
    // 파일은 읽지 않습니다. 기록과 고른 뒤의 처리는 여는 쪽이 전달하고, 닫히면 전달받은 참조를 모두 비웁니다.
    public sealed class TitleSaveSelection : MonoBehaviour
    {
        [SerializeField] private SaveSlotScreen _screen = null;
        [SerializeField, InspectorName("덮어쓰기 팝업 ID")] private int _overwritePopupId = 15002;
        private IReadOnlyDataCatalog _data;
        private IReadOnlyList<SaveSlotEntry> _slots;
        private Func<SaveSlotEntry, bool> _pick;
        private Action _cancelled;
        private bool _newGame;
        public bool IsOpen { get; private set; }

        private void Awake() => _screen.Hide();
        private void OnEnable()
        {
            _screen.SelectionRequested += Select;
            _screen.CloseRequested += Cancel;
        }
        private void OnDisable()
        {
            if (_screen != null)
            {
                _screen.SelectionRequested -= Select;
                _screen.CloseRequested -= Cancel;
            }
            Cancel();
        }

        // pick은 고른 칸으로 실행을 시작했으면 true입니다. false면 창을 유지합니다. cancelled는 고르지 않고 닫을 때 한 번 부릅니다.
        public void Open(IReadOnlyDataCatalog data, IReadOnlyList<SaveSlotEntry> slots, bool newGame, Func<SaveSlotEntry, bool> pick, Action cancelled)
        {
            if (IsOpen || !isActiveAndEnabled) throw new InvalidOperationException("저장 기록 선택 창을 열 수 없는 상태입니다.");
            _data = data ?? throw new ArgumentNullException(nameof(data));
            _pick = pick ?? throw new ArgumentNullException(nameof(pick));
            _cancelled = cancelled ?? throw new ArgumentNullException(nameof(cancelled));
            _slots = slots ?? throw new ArgumentNullException(nameof(slots));
            _newGame = newGame;
            _screen.Show(Ui(51006), _slots, Ui(51802), "↑↓ " + Ui(51506) + " / Enter " + Ui(51507) + " / Esc " + Ui(51508));
            IsOpen = true;
        }

        public void Move(int direction) { if (IsOpen) _screen.Move(direction); }
        public void Submit() { if (IsOpen) _screen.Submit(); }
        // 덮어쓰기 확인이 열려 있으면 그 확인만 닫고 목록으로 돌아갑니다.
        public void Back() { if (IsOpen) _screen.Cancel(); }

        private void Select(int index)
        {
            if (!IsOpen) return;
            SaveSlotEntry slot = _slots[index];
            if (!_newGame || slot.Record == null) { Pick(slot); return; }
            Popup popup = _data.GetTable<Popup>().Get(_overwritePopupId);
            _screen.Confirm(Text(popup.BodyTextID) + "\n" + SaveSlotScreen.FormatDate(slot.Record), Text(popup.Button1TextID), Text(popup.Button2TextID),
                popup.DefaultButton == 1, popup.CancelButton == 1, accepted => { if (accepted) Pick(slot); });
        }

        private void Pick(SaveSlotEntry slot)
        {
            bool started = false;
            try { started = _pick(slot); }
            catch (Exception error) { Debug.LogException(new InvalidOperationException("타이틀에서 고른 칸으로 시작하지 못했습니다.", error), this); }
            if (this == null || !IsOpen) return;
            if (started) Release();
            else _screen.ShowStatus(string.Format(Ui(52104), Ui(52114)));
        }

        private void Cancel()
        {
            if (!IsOpen) return;
            Action cancelled = _cancelled;
            Release();
            cancelled();
        }

        private void Release()
        {
            IsOpen = false;
            _data = null; _slots = null; _pick = null; _cancelled = null;
            if (_screen != null) _screen.Hide();
        }

        private string Ui(int id) => LanguageTextSource.SelectUi(_data, id);
        private string Text(int id) => LanguageTextSource.Select(_data.GetTable<Language>().Get(id));
    }
}
