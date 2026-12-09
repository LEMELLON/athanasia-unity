using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Athanasia.Cards
{
    /// <summary>
    /// Crisp pure UI Toolkit 6-sided tabletop die with a 3x3 pip face
    /// and scheduled tumble transition (zero idle Update() loops).
    /// </summary>
    public class TabletopDieElement : VisualElement
    {
        private readonly VisualElement[] _pips = new VisualElement[9];
        private IVisualElementScheduledItem _rollSchedule;
        private bool _interactive = true;
        private bool _isRolling;
        private int _currentValue = 1;

        public int CurrentValue => _currentValue;
        public bool IsRolling => _isRolling;

        public event Action OnRollRequested;

        public TabletopDieElement()
        {
            AddToClassList("tabletop-die");
            pickingMode = PickingMode.Position;

            var grid = new VisualElement();
            grid.AddToClassList("tabletop-die__grid");
            grid.pickingMode = PickingMode.Ignore;

            for (int r = 0; r < 3; r++)
            {
                var row = new VisualElement();
                row.AddToClassList("tabletop-die__row");
                row.pickingMode = PickingMode.Ignore;

                for (int c = 0; c < 3; c++)
                {
                    var pip = new VisualElement();
                    pip.AddToClassList("tabletop-die__pip");
                    pip.pickingMode = PickingMode.Ignore;
                    _pips[r * 3 + c] = pip;
                    row.Add(pip);
                }

                grid.Add(row);
            }

            Add(grid);
            SetValue(1);

            RegisterCallback<ClickEvent>(evt =>
            {
                if (_interactive && !_isRolling)
                {
                    OnRollRequested?.Invoke();
                    evt.StopPropagation();
                }
            });

            RegisterCallback<DetachFromPanelEvent>(_ => CancelRollAnimation());
        }

        public void SetInteractive(bool interactive)
        {
            _interactive = interactive;
            EnableInClassList("tabletop-die--disabled", !interactive);
        }

        public void SetValue(int value)
        {
            _currentValue = Mathf.Clamp(value, 1, 6);
            ApplyPips(_currentValue);
        }

        public void RollTo(int targetValue, Action onComplete = null)
        {
            int clampedTarget = Mathf.Clamp(targetValue, 1, 6);
            CancelRollAnimation();

            if (panel == null)
            {
                SetValue(clampedTarget);
                onComplete?.Invoke();
                return;
            }

            _isRolling = true;
            AddToClassList("tabletop-die--rolling");

            int step = 0;
            const int totalSteps = 7;

            _rollSchedule = schedule.Execute(() =>
            {
                step++;
                if (step < totalSteps)
                {
                    int face = ((step * 5 + _currentValue) % 6) + 1;
                    ApplyPips(face);
                    EnableInClassList("tabletop-die--rolling", step % 2 == 1);
                }
                else
                {
                    CancelRollAnimation();
                    SetValue(clampedTarget);
                    onComplete?.Invoke();
                }
            }).Every(75);
        }

        private void CancelRollAnimation()
        {
            _rollSchedule?.Pause();
            _rollSchedule = null;
            _isRolling = false;
            RemoveFromClassList("tabletop-die--rolling");
        }

        private void ApplyPips(int value)
        {
            // 3x3 indices:
            // 0 1 2
            // 3 4 5
            // 6 7 8
            bool[] mask = value switch
            {
                1 => new[] { false, false, false, false, true, false, false, false, false },
                2 => new[] { true, false, false, false, false, false, false, false, true },
                3 => new[] { true, false, false, false, true, false, false, false, true },
                4 => new[] { true, false, true, false, false, false, true, false, true },
                5 => new[] { true, false, true, false, true, false, true, false, true },
                6 => new[] { true, false, true, true, false, true, true, false, true },
                _ => new[] { false, false, false, false, true, false, false, false, false }
            };

            for (int i = 0; i < 9; i++)
            {
                _pips[i].EnableInClassList("tabletop-die__pip--visible", mask[i]);
            }
        }
    }
}
