#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using HumanGhost.Data.Definitions;
using UnityEngine;

namespace HumanGhost.Gameplay.Preview
{
    // 개발 시험 창(F8)의 "연출 시험"입니다. PresentationCue 데이터에 있는 사건(SourceKind, SourceID)마다 버튼을 하나 만들고,
    // 누르면 그 사건을 재생기에 보냅니다. 어느 행을 고를지(Weight·조건·Priority)는 재생기가 데이터대로 정합니다.
    // 버튼 목록은 데이터에서 만들므로 기획자가 행을 추가하면 다음 실행부터 버튼이 생깁니다. 코드에 행 번호를 두지 않습니다.
    // 수명: 재생기는 조립자가 소유하며 여기서는 빌려 씁니다. 버튼 문구는 연결 때 한 번 만들고 그리기마다 만들지 않습니다.
    internal sealed partial class EditorTestInstaller
    {
        private PresentationPlayer _presentation;
        private string[] _presentationKinds = Array.Empty<string>();
        private int[] _presentationSources = Array.Empty<int>();
        private string[] _presentationLabels = Array.Empty<string>();
        private int _presentationRequest = -1;

        public void ConnectPresentation(PresentationPlayer player)
        {
            _presentation = player ?? throw new ArgumentNullException(nameof(player));
            var kinds = new List<string>();
            var sources = new List<int>();
            var rows = new List<string>();
            IReadOnlyList<PresentationCue> cues = player.Cues;
            for (int i = 0; i < cues.Count; i++)
            {
                PresentationCue cue = cues[i];
                int index = -1;
                for (int j = 0; j < kinds.Count; j++)
                    if (kinds[j] == cue.SourceKind && sources[j] == cue.SourceID) { index = j; break; }
                if (index < 0) { kinds.Add(cue.SourceKind); sources.Add(cue.SourceID); rows.Add(cue.ID.ToString()); }
                else rows[index] += ", " + cue.ID;
            }
            _presentationKinds = kinds.ToArray();
            _presentationSources = sources.ToArray();
            _presentationLabels = new string[kinds.Count];
            for (int i = 0; i < kinds.Count; i++)
                _presentationLabels[i] = kinds[i] + (sources[i] != 0 ? " · " + sources[i] : "") + "  (행 " + rows[i] + ")";
        }

        private void DrawPresentationTests(bool canUse)
        {
            if (_presentation == null) return;
            GUILayout.Label("연출 시험: 데이터의 사건을 보냅니다. 행 선택·잠금·스킵은 데이터대로 동작합니다. 사건 위치는 보스가 있으면 보스, 없으면 플레이어입니다.", _bossTestLabelStyle);
            GUI.enabled = canUse;
            for (int i = 0; i < _presentationLabels.Length; i++)
                if (GUILayout.Button(_presentationLabels[i], _bossTestButtonStyle)) _presentationRequest = i;
            GUI.enabled = true;
            if (!string.IsNullOrEmpty(_presentation.LastStatus)) GUILayout.Label(_presentation.LastStatus, _bossTestLabelStyle);
        }

        // StepBossTests에서 부릅니다(조립자 LateUpdate 안). 그리기(OnGUI)에서는 요청만 남기고 재생은 여기서 합니다.
        private void StepPresentationTests()
        {
            int request = _presentationRequest;
            _presentationRequest = -1;
            if (request < 0 || _presentation == null || !_canUseTests()) return;
            bool boss = _bossActive && _boss.Actor != null && !_boss.Actor.IsDead && _boss.isActiveAndEnabled;
            Vector3 source = boss ? _boss.transform.position : _player.transform.position;
            _presentation.TryPlay(_presentationKinds[request], _presentationSources[request], source);
        }
    }
}
#endif
