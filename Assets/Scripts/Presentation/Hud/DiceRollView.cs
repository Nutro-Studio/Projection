using System;
using Core.Combat;
using Presentation.Audio;
using UnityEngine;
using UnityEngine.UIElements;

namespace Presentation.Hud
{
    /// <summary>
    /// Tumbles the 3d4 of both sides (faces 0-3), shows a visual row swap when the defender
    /// rolled higher, and settles on the Root-assigned rolls.
    /// </summary>
    public sealed class DiceRollView
    {
        private enum Phase
        {
            Hidden,
            Tumbling,
            SwapPause,
            Swapping,
            Settled
        }

        private const float TumbleSeconds = 0.75f;
        private const float SwapPauseSeconds = 0.55f;
        private const float SwapSeconds = 0.45f;
        private const float FaceChangeSeconds = 0.07f;
        private const float FallbackRowDeltaY = 74f;
        private const int DiceCount = 3;
        private const int DieSides = 4;

        private readonly VisualElement _overlay;
        private readonly Label _title;
        private readonly Label _attackerSideLabel;
        private readonly Label _attackerTotal;
        private readonly Label _defenderTotal;
        private readonly Label _summary;
        private readonly Button _continue;
        private readonly Label[] _attackerDice = new Label[DiceCount];
        private readonly Label[] _defenderDice = new Label[DiceCount];
        private readonly System.Random _tumbleRandom = new();

        private CombatReport _report;
        private ConversionReport _conversionReport;
        private Phase _phase = Phase.Hidden;
        private float _phaseLeft;
        private float _nextFaceChange;

        public bool IsVisible => _phase != Phase.Hidden;

        public DiceRollView(VisualElement root)
        {
            _overlay = root.Q<VisualElement>("combat-overlay");
            _title = root.Q<Label>("combat-title");
            _attackerTotal = root.Q<Label>("attacker-total");
            _defenderTotal = root.Q<Label>("defender-total");
            _summary = root.Q<Label>("combat-summary");
            _continue = root.Q<Button>("combat-continue");
            _continue.clicked += Dismiss;

            var sideLabels = root.Query<Label>(className: "dice-side").ToList();
            _attackerSideLabel = sideLabels.Count > 0 ? sideLabels[0] : null;

            for (int i = 0; i < DiceCount; i++)
            {
                _attackerDice[i] = root.Q<Label>($"attacker-die-{i + 1}");
                _defenderDice[i] = root.Q<Label>($"defender-die-{i + 1}");
            }

            _overlay.style.display = DisplayStyle.None;
        }

        public void Play(CombatReport report)
        {
            _report = report;
            _conversionReport = null;
            if (_attackerSideLabel != null) _attackerSideLabel.text = "Attacker";
            StartTumble(HudText.BattleTitle(report));
        }

        public void PlayConversion(ConversionReport report)
        {
            _conversionReport = report;
            _report = null;
            if (_attackerSideLabel != null) _attackerSideLabel.text = "Converter";
            StartTumble(HudText.ConversionTitle(report));
        }

        private void StartTumble(string titleText)
        {
            _phase = Phase.Tumbling;
            _phaseLeft = TumbleSeconds;
            _nextFaceChange = 0f;
            ResetRowOffsets();

            _title.text = titleText;
            _attackerTotal.text = string.Empty;
            _defenderTotal.text = string.Empty;
            _summary.text = string.Empty;
            _continue.style.visibility = Visibility.Hidden;
            _overlay.style.display = DisplayStyle.Flex;
            SoundBoard.Play(Sfx.Dice);
        }

        public void Tick(float deltaTime)
        {
            if (_phase == Phase.Hidden || _phase == Phase.Settled) return;

            _phaseLeft -= deltaTime;

            switch (_phase)
            {
                case Phase.Tumbling:
                    if (_phaseLeft <= 0f)
                    {
                        OnTumbleFinished();
                        return;
                    }

                    _nextFaceChange -= deltaTime;
                    if (_nextFaceChange <= 0f)
                    {
                        _nextFaceChange = FaceChangeSeconds;
                        ShowRandomFaces(_attackerDice);
                        ShowRandomFaces(_defenderDice);
                    }

                    break;

                case Phase.SwapPause:
                    if (_phaseLeft <= 0f)
                    {
                        _phase = Phase.Swapping;
                        _phaseLeft = SwapSeconds;
                    }

                    break;

                case Phase.Swapping:
                    if (_phaseLeft <= 0f)
                    {
                        SettleFinal();
                        return;
                    }

                    float progress = 1f - Mathf.Clamp01(_phaseLeft / SwapSeconds);
                    float eased = progress * progress * (3f - 2f * progress);
                    float deltaY = ComputeRowDeltaY();
                    ApplyRowOffsets(deltaY * eased);
                    break;
            }
        }

        public void Dismiss()
        {
            if (_phase != Phase.Hidden && _phase != Phase.Settled)
            {
                SettleFinal();
                return;
            }

            _phase = Phase.Hidden;
            _report = null;
            _conversionReport = null;
            ResetRowOffsets();
            _overlay.style.display = DisplayStyle.None;
        }

        private void OnTumbleFinished()
        {
            GetRawData(out var rawAttackerRolls, out var rawDefenderRolls, out int rawAttackerSum, out int rawDefenderSum);

            if (rawDefenderSum > rawAttackerSum)
            {
                ShowFaces(_attackerDice, rawAttackerRolls);
                ShowFaces(_defenderDice, rawDefenderRolls);
                _attackerTotal.text = HudText.DiceTotal(rawAttackerSum);
                _defenderTotal.text = HudText.DiceTotal(rawDefenderSum);
                _summary.text = _conversionReport != null
                    ? "Defender rolled higher — swapping to Converter!"
                    : "Defender rolled higher — swapping to Attacker!";

                _phase = Phase.SwapPause;
                _phaseLeft = SwapPauseSeconds;
                return;
            }

            SettleFinal();
        }

        private void SettleFinal()
        {
            _phase = Phase.Settled;
            ResetRowOffsets();
            SoundBoard.Play(_conversionReport != null ? Sfx.TurnStart : Sfx.Battle);

            GetRawData(out var rawAttackerRolls, out var rawDefenderRolls, out int rawAttackerSum, out int rawDefenderSum);
            bool swapped = rawDefenderSum > rawAttackerSum;

            var finalAttackerRolls = swapped ? rawDefenderRolls : rawAttackerRolls;
            var finalDefenderRolls = swapped ? rawAttackerRolls : rawDefenderRolls;

            ShowFaces(_attackerDice, finalAttackerRolls);
            ShowFaces(_defenderDice, finalDefenderRolls);

            if (_conversionReport != null)
            {
                _attackerTotal.text = HudText.DiceTotal(_conversionReport.ZealotAssignedRoll);
                _defenderTotal.text = HudText.DiceTotal(_conversionReport.DefenderAssignedRoll);
                _summary.text = HudText.ConversionSummary(_conversionReport);
            }
            else
            {
                var result = _report.Result;
                _attackerTotal.text = HudText.DiceTotal(result.AttackerAssignedRoll);
                _defenderTotal.text = HudText.DiceTotal(result.DefenderAssignedRoll);
                _summary.text = HudText.BattleSummary(_report);
            }

            _continue.style.visibility = Visibility.Visible;
        }

        private void GetRawData(
            out (int roll1, int roll2, int roll3) attackerRolls,
            out (int roll1, int roll2, int roll3) defenderRolls,
            out int attackerSum,
            out int defenderSum)
        {
            if (_conversionReport != null)
            {
                attackerRolls = _conversionReport.ZealotRolls;
                defenderRolls = _conversionReport.DefenderRolls;
                attackerSum = _conversionReport.ZealotRawSum;
                defenderSum = _conversionReport.DefenderRawSum;
                return;
            }

            var result = _report.Result;
            attackerRolls = result.AttackerRolls;
            defenderRolls = result.DefenderRolls;
            attackerSum = result.AttackerRawSum;
            defenderSum = result.DefenderRawSum;
        }

        private float ComputeRowDeltaY()
        {
            float topY = _attackerDice[0].worldBound.center.y;
            float bottomY = _defenderDice[0].worldBound.center.y;
            float diff = bottomY - topY;
            return diff > 10f ? diff : FallbackRowDeltaY;
        }

        private void ApplyRowOffsets(float offsetY)
        {
            var down = new Translate(0f, offsetY);
            var up = new Translate(0f, -offsetY);

            for (int i = 0; i < DiceCount; i++)
            {
                _attackerDice[i].style.translate = down;
                _defenderDice[i].style.translate = up;
            }

            _attackerTotal.style.translate = down;
            _defenderTotal.style.translate = up;
        }

        private void ResetRowOffsets()
        {
            for (int i = 0; i < DiceCount; i++)
            {
                _attackerDice[i].style.translate = StyleKeyword.Null;
                _defenderDice[i].style.translate = StyleKeyword.Null;
            }

            _attackerTotal.style.translate = StyleKeyword.Null;
            _defenderTotal.style.translate = StyleKeyword.Null;
        }

        private void ShowRandomFaces(Label[] dice)
        {
            for (int i = 0; i < dice.Length; i++)
            {
                dice[i].text = _tumbleRandom.Next(0, DieSides).ToString();
            }
        }

        private static void ShowFaces(Label[] dice, (int roll1, int roll2, int roll3) rolls)
        {
            dice[0].text = rolls.roll1.ToString();
            dice[1].text = rolls.roll2.ToString();
            dice[2].text = rolls.roll3.ToString();
        }
    }
}
