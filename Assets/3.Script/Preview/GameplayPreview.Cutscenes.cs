using System;
using HumanGhost.Gameplay.Adapters;
using HumanGhost.Gameplay.Presentation;
using UnityEngine;

namespace HumanGhost.Gameplay.Preview
{
    // 맵 흐름만 연결합니다. 준비·재생·입력·모달 수명은 공용 실행 담당이 재사용합니다.
    public sealed partial class GameplayPreview
    {
        [SerializeField, InspectorName("공용 컷씬 실행 담당")] private CutsceneHost _cutscenes = null;
        [SerializeField, InspectorName("공용 컷씬 프리팹")] private CutsceneHost _cutscenePrefab = null;
        [SerializeField, InspectorName("시연 마무리 문구 Language ID")] private int[] _endingTextIds = { 30352 };
        [SerializeField, InspectorName("보스 처치 뒤 엔딩 대기(밀리초)"), Min(0)] private int _endingDelayMs = 2000;
        [SerializeField, InspectorName("마무리 문구 표시 시간(밀리초)"), Min(1)] private int _endingNoticeMs = 3000;
        private int _endingWaitMilliseconds;
        private GameObject _cutsceneRoot;
        private DemoEndingFlow _ending;
        private bool _endingReturnPending;
        // 시연 마무리 문구부터 타이틀 복귀까지 피해를 막는 중인지입니다.
        private bool _endingDamageBlocked;
        // 명부 조사는 Cutscene Ledger 대신 Dialogue(LEDGER_INVESTIGATE)를 사용합니다. GameplayPreview.Dialogues 참고.
        private int _endingCutsceneId;
        private void ConnectCutsceneData()
        {
            _endingCutsceneId = CutsceneSequenceSource.FindId(_catalog, CutsceneSequenceSource.EndingKey);
            bool viewed = _endingCutsceneId != 0 && Array.IndexOf(_progress.ViewedCutscenes, _endingCutsceneId) >= 0;
            _ending = _stageRoles.IsBoss(_stageId) ? new DemoEndingFlow(viewed && _progress.HasDefeatedBoss(_stageId)) : null;
        }
        private Action _afterCutscene;
        private int _pendingCutsceneId;

        private bool BeginCutscene(int id, Action complete)
        {
            if (_afterCutscene != null || _modalBlocked || _leaving || _saveLocked || _actor.IsDead) return false;
            if (_cutscenes == null)
                _cutscenes = CutsceneHost.Create(_cutscenePrefab, transform, _shrineModalBinding, out _cutsceneRoot);
            if (!_cutscenes.TryPlay(_catalog, id, _audio)) return false;
            _pendingCutsceneId = id;
            _afterCutscene = complete;
            RefreshDamageBlock();
            return true;
        }
        // 피해 차단은 네 소유자(컷씬·시연 마무리·잠금 연출·보스 전환) 상태의 합입니다. 각자 자기 상태만 바꾸고 이것을 불러
        // 먼저 끝난 쪽이 다른 쪽의 차단을 풀지 않게 합니다.
        private void RefreshDamageBlock()
            => _actor?.SetCutsceneDamageBlocked(_afterCutscene != null || _endingDamageBlocked || _presentationLocked || _bossPhaseRunning);

        private void StepCutsceneFlow()
        {
            if (_endingReturnPending && !_modalBlocked && !LoadingScreen.IsActive)
            {
                _endingReturnPending = false;
                try { ReturnToTitle(); }
                catch (Exception error) { FailEnding(error); }
            }
            if (_afterCutscene == null) return;
            CutsceneEndReason reason = CutsceneEndReason.Cancelled;
            if (_cutscenes != null && !_cutscenes.TryTakeResult(out reason)) return;
            Action complete = _afterCutscene;
            _afterCutscene = null;
            RefreshDamageBlock();
            int id = _pendingCutsceneId;
            _pendingCutsceneId = 0;
            if (!reason.AllowsProgress())
            {
                if (id == _endingCutsceneId)
                {
                    _ending?.EndMovie(reason);
                    if (reason == CutsceneEndReason.Failed) ReportCutsceneError(new InvalidOperationException("엔딩 재생에 실패했습니다. 영상 파일과 재생 로그를 확인해 주세요."));
                }
                return;
            }
            _progress.MarkCutsceneViewed(id);
            try { complete(); }
            catch (Exception error) { FailEnding(new InvalidOperationException("컷씬 종료 후 진행 연결에 실패했습니다.", error)); }
        }
        private void TryStartEnding()
        {
            if (HasPendingDialogue || _ending == null || _ending.Phase != DemoEndingPhase.Waiting || _endingCutsceneId == 0 || !_progress.HasDefeatedBoss(_stageId)
                || _afterCutscene != null || _modalBlocked || _saveLocked || _leaving || _actor.IsDead
                || (_textbox != null && _textbox.IsOpen)
                || _actor.CurrentState == HumanGhost.Data.Definitions.StateKey.Execute
                // 보스 최후 연출이 재생 중이면 끝날 때까지 기다립니다(설계 10.6). 연출이 없거나 실패해도 아래 대기 뒤 엔딩은 그대로 진행합니다.
                || (_presentationPlayer != null && _presentationPlayer.IsPlaying)) return;
            // 1114 A2: 처치(처형·대화 종료 포함) 뒤 정해진 시간이 지나야 영상을 시작합니다.
            _endingWaitMilliseconds += Math.Min(_gameElapsedMilliseconds, _endingDelayMs - _endingWaitMilliseconds);
            if (_endingWaitMilliseconds < _endingDelayMs || (_audio != null && _audio.IsMusicFadingOut)) return;
            try
            {
                if (BeginCutscene(_endingCutsceneId, () => _ending.EndMovie(CutsceneEndReason.Completed)))
                    _ending.TryBegin(true);
            }
            catch (Exception error) { FailEnding(error); }
        }

        private bool CanFinishDemo() => _ending != null && _ending.CanFinish;
        private void FinishDemo()
        {
            if (!CanFinishDemo() || _textbox == null || _textbox.IsOpen || _modalBlocked || _saveLocked || _leaving || _actor.IsDead) return;
            try
            {
                if (_loadingPrefab == null) throw new InvalidOperationException("타이틀 복귀 화면을 연결해 주세요.");
                if (!_ending.TryFinish()) return;
                DemoEndingFlow flow = _ending;
                _endingDamageBlocked = true; RefreshDamageBlock();
                var text = new LanguageTextSource(_catalog);
                string notice = string.Join("\n", Array.ConvertAll(_endingTextIds, id => text.Read(id, LanguageSettings.Current)));
                // 1114 A2 기획 제안: 검은 화면 가운데 문구, 정해진 시간 뒤 또는 넘기기 입력으로 타이틀.
                bool opened = _textbox.OpenBlackout(notice, _endingNoticeMs,
                    () =>
                    {
                        if (this == null || !isActiveAndEnabled || !ReferenceEquals(_ending, flow)) return;
                        if (_actor != null && !_actor.IsDead && flow.Complete()) _endingReturnPending = true;
                        else { flow.Fail(); _endingDamageBlocked = false; RefreshDamageBlock(); }
                    });
                if (!opened) { flow.Fail(); _endingDamageBlocked = false; RefreshDamageBlock(); }
            }
            catch (Exception error) { FailEnding(error); }
        }
        private void ReportCutsceneError(Exception error)
        {
            if (_shrineModalBinding != null) _shrineModalBinding.Report(error, this, "엔딩·컷씬 진행");
            else Debug.LogException(error, this);
        }
        private void FailEnding(Exception error)
        {
            _ending?.Fail(); _endingReturnPending = false;
            _endingDamageBlocked = false; RefreshDamageBlock();
            ReportCutsceneError(error);
        }
        private void DisconnectCutscenes()
        {
            _ending = null; _endingReturnPending = false; _endingWaitMilliseconds = 0;
            if (_afterCutscene != null && _cutscenes != null)
            {
                _cutscenes.Cancel();
                _cutscenes.TryTakeResult(out _);
            }
            _afterCutscene = null;
            _pendingCutsceneId = 0;
            _endingDamageBlocked = false; RefreshDamageBlock();
            if (_cutsceneRoot != null)
            {
                _cutsceneRoot.SetActive(false);
                Destroy(_cutsceneRoot); _cutsceneRoot = null; _cutscenes = null;
            }
        }
    }
}
