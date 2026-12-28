using System;
using System.Collections.Generic;
using System.Linq;
using HumanGhost.Data.Definitions;
using HumanGhost.Gameplay.Adapters;
using HumanGhost.Gameplay.Presentation;
using UnityEngine;
namespace HumanGhost.Gameplay.Preview
{
    public sealed partial class GameplayPreview
    {
        [Serializable] private sealed class BossLine { public int SpeakerTextID = 0, TextID = 0; }
        [Serializable] private sealed class BossDialogue { public int DialogueID = 0; public BossLine[] Lines = null; }
        // 이 보스의 페이즈 진입 대사입니다(BossState ID → 대사). 보스가 있는 방에서만 채우고 조립자 해제 때 비웁니다.
        private readonly Dictionary<int, BossDialogue> _bossPhaseDialogues = new Dictionary<int, BossDialogue>();
        // 진행 중인 전환의 대사입니다. 대사 없는 페이즈는 null입니다.
        private BossDialogue _bossPhaseDialogue;
        // 전환 대사 동안의 게임 정지 소유자 표식입니다.
        private readonly object _bossPhasePauseOwner = new object();
        private bool _bossPhaseRunning;
        private int _bossPhaseLine;
        private int _bossPhaseElapsedMilliseconds;

        // 2페이즈 뷰 연결(카메라·걷기 소리·경고 범위)은 EnemyViewInstaller가 소유합니다. 여기서는 전환 진행과 대사만 맡습니다.
        private void ConnectBossPhaseData()
        {
            _bossPhaseDialogues.Clear();
            if (!_bossActive) return;
            // 페이즈 수와 대사 유무는 데이터가 정합니다. 뒤 페이즈가 없거나 대사가 없는 보스도 정상입니다.
            foreach (BossState state in _boss.Actor.Definition.States)
            {
                if (state.Phase <= 0) continue;
                foreach (Dialogue row in _catalog.GetTable<Dialogue>().All)
                {
                    if (row.TriggerType != "BOSS_STATE_ENTER" || row.TriggerTargetID != state.ID) continue;
                    if (_bossPhaseDialogues.ContainsKey(state.ID))
                    { Debug.LogWarning($"보스 상태 {state.ID}의 전환 대사가 여러 개라 첫 행만 사용합니다. 제외한 대사: {row.ID}", this); continue; }
                    _bossPhaseDialogues.Add(state.ID, ReadBossDialogue(row));
                }
            }
        }
        // 있는 대사의 내용이 잘못된 경우만 데이터 오류로 전달합니다.
        private BossDialogue ReadBossDialogue(Dialogue row)
        {
            string file = System.IO.Path.GetFileNameWithoutExtension(row.LineFile);
            TextAsset asset = _data.Assets.JsonFiles.FirstOrDefault(json => json != null && json.name == file);
            BossDialogue dialogue = asset == null ? null : JsonUtility.FromJson<BossDialogue>(asset.text);
            if (dialogue == null || dialogue.DialogueID != row.ID || dialogue.Lines == null || dialogue.Lines.Length == 0 ||
                dialogue.Lines.Any(line => line == null || line.TextID <= 0 || line.SpeakerTextID <= 0))
                throw new InvalidOperationException($"보스 페이즈 대사 {row.ID}({row.LineFile})의 데이터가 유효하지 않습니다.");
            foreach (BossLine line in dialogue.Lines)
            { _catalog.GetTable<Language>().Get(line.TextID); _catalog.GetTable<Language>().Get(line.SpeakerTextID); }
            return dialogue;
        }
        private bool StepBossPhase()
        {
            if (!_subscribed || !_bossActive || !_boss.Actor.IsTransitioning) return false;
            if (!_bossPhaseRunning)
            {
                // 전환과 같은 순간 플레이어가 죽었으면 전환을 시작하지 않고 사망 재시작을 진행합니다(시작한 뒤에는 피해가 막혀 죽지 않습니다).
                if (_actor.IsDead) return false;
                if (_modalBlocked || _saveLocked || _leaving || LoadingScreen.IsActive || (_textbox != null && _textbox.IsOpen)) return true;
                // 연출 사건을 먼저 보냅니다. 흔들림·번쩍은 연출 데이터가 정합니다(설계 11.2: 직접 재생하던 카메라 흔들림 제거).
                // 잠금 연출이면 게임 시간이 멈추므로, 아래 700ms 대기는 연출이 끝난 뒤부터 셉니다.
                SendBossPhasePresentation();
                _bossPhaseRunning = true; _bossPhaseElapsedMilliseconds = 0; _bossPhaseLine = 0;
                _bossPhaseDialogues.TryGetValue(_boss.Actor.Phase.ID, out _bossPhaseDialogue);
                RefreshDamageBlock(); SetGameInputLocked(true);
                _enemyView?.FlashBossTransition();
            }
            if (_modalBlocked || _saveLocked || _leaving || LoadingScreen.IsActive) return true;
            _bossPhaseElapsedMilliseconds += Math.Min(_gameElapsedMilliseconds, 700 - _bossPhaseElapsedMilliseconds);
            if (_bossPhaseElapsedMilliseconds < 700) return true;
            if (_textbox != null && _bossPhaseDialogue != null && !_progress.HasViewedDialogue(_bossPhaseDialogue.DialogueID)
                && _bossPhaseLine < _bossPhaseDialogue.Lines.Length)
            {
                if (_speed != null) _speed.State.SetPauseOwner(_bossPhasePauseOwner, true);
                if (!_textbox.IsOpen)
                {
                    var line = _bossPhaseDialogue.Lines[_bossPhaseLine];
                    _textbox.Open(new[] { new DialogueLine(line.SpeakerTextID, line.TextID) }, new LanguageTextSource(_catalog), LanguageSettings.Current, true, () => _bossPhaseLine++);
                }
                return true;
            }
            if (_bossPhaseDialogue != null) _progress.MarkDialogueViewed(_bossPhaseDialogue.DialogueID);
            DisconnectBossPhase();
            _boss.Actor.CompletePhaseTransition();
            _enemyView?.FlashBossTransition();
            return false;
        }
        private void DisconnectBossPhase()
        {
            if (_speed != null) _speed.State.SetPauseOwner(_bossPhasePauseOwner, false);
            _bossPhaseDialogue = null;
            if (!_bossPhaseRunning) return;
            _bossPhaseRunning = false;
            RefreshDamageBlock();
            if (_input != null && _actor != null) SetGameInputLocked(false);
        }
    }
}
