using UnityEngine;

namespace FearExposure.Level1
{
    /// <summary>
    /// STEP 4 - Elevator Exposure (4-5 min).
    /// The player enters the cab; the rooftop (R) button glows. EVERY floor button keeps working - the
    /// player may visit 25 / 75 / G first if they like (agency). The step completes when the player
    /// arrives at the destination floor (rooftop) inside the cab. While riding, the player can look out
    /// through the glass or face the door, and can still turn.
    /// </summary>
    public class ElevatorRideStep : LevelStep
    {
        [Header("Scene references")]
        [SerializeField] private ElevatorController elevator;
        [Tooltip("Zone covering the floor inside the cab (used only for the 'press the button' hint).")]
        [SerializeField] private ZoneVolume cabZone;
        [Tooltip("ALL floor buttons on the cab panel, in any order. Each needs a WorldButton component.")]
        [SerializeField] private WorldButton[] panelButtons;
        [Tooltip("Which entry of Panel Buttons is the destination (used only if Destination Label is not found).")]
        [SerializeField] private int destinationButtonIndex = 2;
        [Tooltip("Label of the destination floor in the elevator's Floors list.")]
        [SerializeField] private string destinationLabel = "R";

        [Header("Reward")]
        [SerializeField] private int courageReward = 10;

        [Header("Messages")]
        [SerializeField, TextArea] private string enterMessage = "Step inside the elevator when you are ready.";
        [SerializeField, TextArea] private string pressMessage = "Press the glowing button to travel up to the rooftop.";
        [SerializeField, TextArea] private string stepInsideMessage = "Step fully inside the elevator first.";
        [SerializeField, TextArea] private string rideMessage = "The elevator will rise slowly. You can look out through the glass, or face the door - your choice.";
        [SerializeField, TextArea] private string arrivedMessage = "You have arrived. Take a slow breath.";
        [SerializeField, TextArea] private string otherFloorMessage = "You are on floor {0}. Explore if you like - press R in the elevator when you are ready for the rooftop.";

        private WorldButton _destination;
        private bool _done;

        protected override void OnBegin()
        {
            _done = false;
            _destination = FindDestinationButton();

            // Buttons are NOT locked any more - only highlighted.
            if (_destination != null) _destination.SetAttention(true);
            Say(enterMessage);

            if (cabZone != null) cabZone.Entered += OnCabEntered;
            elevator.Departed += OnDeparted;
            elevator.Arrived += OnArrived;

            // The player may already be at the destination (they rode there early).
            ElevatorController.Floor here = elevator.CurrentFloor;
            if (!elevator.IsMoving && here != null && IsDestination(here)
                && elevator.PlayerFloorIndex() == elevator.CurrentFloorIndex)
            {
                Complete();
            }
        }

        private WorldButton FindDestinationButton()
        {
            int idx = elevator != null ? elevator.IndexOf(destinationLabel) : -1;
            if (idx >= 0 && elevator.Floors[idx].cabButton != null) return elevator.Floors[idx].cabButton;
            if (panelButtons != null && destinationButtonIndex >= 0 && destinationButtonIndex < panelButtons.Length)
                return panelButtons[destinationButtonIndex];
            return null;
        }

        private bool IsDestination(ElevatorController.Floor f)
        {
            return f != null && string.Equals(f.label, destinationLabel, System.StringComparison.OrdinalIgnoreCase);
        }

        private void OnCabEntered()
        {
            if (_done || elevator.IsMoving) return;
            Say(elevator.IsPlayerInsideCab() ? pressMessage : stepInsideMessage);
        }

        private void OnDeparted(ElevatorController.Floor from, bool rider)
        {
            if (_done || !rider) return;
            Say(rideMessage);
        }

        private void OnArrived(ElevatorController.Floor floor, bool rider)
        {
            if (_done || !rider) return;
            if (IsDestination(floor)) Complete();
            else Say(string.Format(otherFloorMessage, floor.label).Replace("press R in the elevator", "press the R (roof) button in the elevator"), 8f);
        }

        private void Complete()
        {
            if (_done) return;
            _done = true;
            Award(courageReward, "Rode the elevator to the rooftop");
            Say(arrivedMessage, 6f);
            Finish();
        }

        protected override void OnSkip()
        {
            if (elevator != null) elevator.RequestFloor(destinationLabel);
        }

        protected override void OnFinished()
        {
            if (cabZone != null) cabZone.Entered -= OnCabEntered;
            if (_destination != null) _destination.SetAttention(false);
            if (elevator != null)
            {
                elevator.Departed -= OnDeparted;
                elevator.Arrived -= OnArrived;
            }
        }

        public override void Validate(ValidationReport report)
        {
            report.Require(elevator, "Elevator", this);
            if (elevator != null) elevator.Validate(report);
            if (elevator != null && elevator.IndexOf(destinationLabel) < 0 && elevator.Floors.Count > 0)
                report.Warn("No elevator floor is labelled '" + destinationLabel + "'.", this);
        }
    }
}
