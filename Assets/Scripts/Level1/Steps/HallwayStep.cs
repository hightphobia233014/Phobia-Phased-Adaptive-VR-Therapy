using System.Collections;
using UnityEngine;

namespace FearExposure.Level1
{
    /// <summary>
    /// STEP 3 - Explore the Room and Hallway (3-4 min).
    /// A door opens to the hallway. Floor arrows lead to the elevator. Near the elevator the player
    /// presses the small call button, which opens the elevator doors.
    /// </summary>
    public class HallwayStep : LevelStep
    {
        [Header("Scene references")]
        [Tooltip("Optional door between the room and the hallway (leave empty for open layouts).")]
        [SerializeField] private SlidingDoor roomDoor;
        [Tooltip("Floor arrows from the room to the elevator.")]
        [SerializeField] private GuidePath floorGuide;
        [Tooltip("Zone in front of the elevator doors.")]
        [SerializeField] private ZoneVolume elevatorLobbyZone;
        [Tooltip("The small button beside the elevator door.")]
        [SerializeField] private WorldButton callButton;
        [SerializeField] private ElevatorController elevator;

        [Header("Reward")]
        [SerializeField] private int courageReward = 5;

        [Header("Messages")]
        [SerializeField, TextArea] private string doorMessage = "Follow the glowing arrows on the floor to find the elevator.";
        [SerializeField, TextArea] private string foundMessage = "You found the elevator. Press the small button beside the door.";
        [SerializeField, TextArea] private string openedMessage = "The elevator is here. Step inside when you are ready.";

        private bool _found;
        private bool _pressed;

        protected override void OnBegin()
        {
            _found = false;
            _pressed = false;

            if (roomDoor != null) roomDoor.Open();
            floorGuide.Show();
            if (callButton != null)
            {
                callButton.SetInteractable(true);
                callButton.SetAttention(true);
            }
            Say(doorMessage);

            if (elevatorLobbyZone != null) elevatorLobbyZone.Entered += OnLobbyEntered;
            if (callButton != null) callButton.Pressed += OnCallPressed;
            if (elevator != null) elevator.Arrived += OnElevatorArrived;
        }

        // The elevator is free to use at any time now. If the player already got in and rode it
        // (or opened it from inside), the hallway step is done.
        private void OnElevatorArrived(ElevatorController.Floor floor, bool rider)
        {
            if (_pressed) return;
            if (rider || elevator.CabDoorOpen) OnCallPressed();
        }

        private void OnLobbyEntered()
        {
            if (_found) return;
            _found = true;
            Say(foundMessage);
            if (callButton != null)
            {
                callButton.SetInteractable(true);
                callButton.SetAttention(true);
            }
        }

        private void OnCallPressed()
        {
            if (_pressed) return;
            _pressed = true;
            _found = true;
            if (callButton != null)
            {
                callButton.SetAttention(false);
                callButton.SetInteractable(false);
            }
            Award(courageReward, "Found the elevator");
            if (elevator != null) elevator.OpenCabDoor();
            StartCoroutine(FinishWhenDoorOpen());
        }

        private IEnumerator FinishWhenDoorOpen()
        {
            float waited = 0f;
            while (!elevator.CabDoorOpen && waited < 8f)
            {
                waited += Time.deltaTime;
                yield return null;
            }
            Say(openedMessage);
            Finish();
        }

        protected override void OnSkip()
        {
            if (roomDoor != null) roomDoor.Open();
            if (elevator != null) elevator.OpenCabDoor();
        }

        protected override void OnFinished()
        {
            if (elevatorLobbyZone != null) elevatorLobbyZone.Entered -= OnLobbyEntered;
            if (elevator != null) elevator.Arrived -= OnElevatorArrived;
            if (callButton != null)
            {
                callButton.Pressed -= OnCallPressed;
                callButton.SetAttention(false);
                callButton.SetInteractable(false);
            }
            if (floorGuide != null) floorGuide.Hide();
        }

        public override void Validate(ValidationReport report)
        {
            // RoomDoor is optional for open-concept layouts
            report.Require(floorGuide, "Floor Guide", this);
            report.Require(elevatorLobbyZone, "Elevator Lobby Zone", this);
            report.Require(callButton, "Call Button", this);
            report.Require(elevator, "Elevator", this);
            if (roomDoor != null) roomDoor.Validate(report);
            if (floorGuide != null) floorGuide.Validate(report);
            if (callButton != null) callButton.Validate(report);
        }
    }
}
