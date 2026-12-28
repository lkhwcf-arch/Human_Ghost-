using System;
using System.Collections.Generic;
using HumanGhost.Data.Definitions;
using HumanGhost.Gameplay.Adapters;
using UnityEngine;

namespace HumanGhost.Gameplay.Preview
{
    public sealed partial class GameplayPreview
    {
        private readonly Queue<int> _firstNotices = new Queue<int>();
        private readonly HashSet<int> _queuedFirstNotices = new HashSet<int>();
        private int _showingFirstNotice;
        private bool? _firstNoticeCompleted;

        private void QueueFirstNotice(int id)
        {
            if (id > 0 && !_progress.HasViewedNotice(id) && _queuedFirstNotices.Add(id)) _firstNotices.Enqueue(id);
        }
        private void QueueAvailableFirstNotices()
        {
            // 재화별 첫 안내 문구는 Currency.FirstNoticeTextID가 정합니다(11/19 데이터 이전).
            foreach (Currency currency in _catalog.GetTable<Currency>().All)
                if (_progress.Rewards.Wallet.GetBalance(currency.ID) > 0) QueueFirstNotice(CurrencyFirstNotice(currency));
            QueueFirstNotice(SkillFirstNotice());
        }
        private static int CurrencyFirstNotice(Currency currency) => currency.ContentEnabled ? currency.FirstNoticeTextID ?? 0 : 0;
        // 지금 가진 스킬의 첫 안내 문구(Skill.FirstNoticeTextID)입니다. 스킬이 없으면 0입니다.
        private int SkillFirstNotice() => _actor.HasSkill ? _catalog.GetTable<Skill>().Get(_skillId).FirstNoticeTextID ?? 0 : 0;
        // 이 안내 문구를 첫 안내로 쓰는 재화·스킬의 그림 키(NoticeIcon)입니다. 없으면 빈 문자열(그림 없는 목표 안내 띠)입니다.
        private string FirstNoticeIcon(int textId)
        {
            foreach (Currency currency in _catalog.GetTable<Currency>().All)
                if (CurrencyFirstNotice(currency) == textId) return currency.NoticeIcon;
            foreach (Skill skill in _catalog.GetTable<Skill>().All)
                if (skill.ContentEnabled && skill.FirstNoticeTextID == textId) return skill.NoticeIcon;
            return "";
        }
        private void StepFirstNotices()
        {
            if (_interactor != null && _interactor.IsShrinePromptVisible) QueueFirstNotice(30363);
            if (_firstNoticeCompleted.HasValue)
            {
                int id = _showingFirstNotice;
                bool completed = _firstNoticeCompleted.Value;
                _firstNoticeCompleted = null; _showingFirstNotice = 0;
                if (completed)
                {
                    _queuedFirstNotices.Remove(id);
                    _progress.MarkNoticeViewed(id);
                }
                else _firstNotices.Enqueue(id);
            }
            if (!_subscribed || _showingFirstNotice != 0 || _firstNotices.Count == 0 || _textbox == null || _textbox.IsOpen || _textbox.IsObjectiveOpen || _textbox.IsNoticeOpen ||
                _speed == null || !CanPause() || HasPendingDialogue || (_cutscenes != null && _cutscenes.IsBusy) ||
                (_shrineScreen != null && _shrineScreen.IsOpen) || (_pause != null && _pause.IsOpen)) return;
            int next = _firstNotices.Dequeue();
            if (_progress.HasViewedNotice(next)) { _queuedFirstNotices.Remove(next); return; }
            var scope = _progressScope;
            if (scope == null || scope.IsDisposed) return;
            _showingFirstNotice = next;
            try
            {
                string text = new LanguageTextSource(_catalog).Read(next, LanguageSettings.Current);
                Action<bool> closed = scope.Guard<bool>(completed => _firstNoticeCompleted = completed);
                // 재화 첫 안내처럼 데이터가 그림을 정한 안내는 보상 안내로, 나머지는 목표 안내 띠로 보여 줍니다.
                string icon = FirstNoticeIcon(next);
                bool shown = icon.Length > 0 ? _textbox.TryShowReward(text, icon, closed) : _textbox.TryShowObjective(text, closed);
                if (!shown)
                { _showingFirstNotice = 0; _firstNotices.Enqueue(next); }
            }
            catch
            {
                _showingFirstNotice = 0; _firstNotices.Enqueue(next);
                throw;
            }
        }
        private void DisconnectFirstNotices()
        {
            bool showing = _showingFirstNotice != 0;
            _showingFirstNotice = 0; _firstNoticeCompleted = null;
            _firstNotices.Clear(); _queuedFirstNotices.Clear();
            if (showing && _textbox != null) _textbox.CancelObjective();
        }
    }
}
