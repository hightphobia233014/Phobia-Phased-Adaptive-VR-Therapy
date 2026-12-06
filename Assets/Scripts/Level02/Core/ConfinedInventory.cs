using System;
using UnityEngine;

namespace FearExposure.Confined
{
    /// <summary>
    /// What the maintenance worker carries between sections: the 5 batteries (S2 -> S3 generator)
    /// and the health portions (S3 med cupboard -> S4 oxygen loss). The fuse is carried in the hand.
    /// </summary>
    public class ConfinedInventory : MonoBehaviour
    {
        public static ConfinedInventory Instance { get; private set; }

        [SerializeField] private int batteriesNeeded = 5;
        [SerializeField] private int medicinesRecommended = 3;

        public int Batteries { get; private set; }
        public int BatteriesInstalled { get; private set; }
        public int Medicines { get; private set; }
        public int MedicinesUsed { get; private set; }
        public int BatteriesNeeded => batteriesNeeded;
        public int MedicinesRecommended => medicinesRecommended;

        public event Action Changed;

        private int _snapBatteries, _snapInstalled, _snapMeds, _snapUsed;

        private void Awake() { Instance = this; }
        private void OnDestroy() { if (Instance == this) Instance = null; }

        public void Add(PickupKind kind, int amount = 1)
        {
            if (kind == PickupKind.Battery) Batteries += amount;
            else if (kind == PickupKind.Medicine) Medicines += amount;
            Changed?.Invoke();
        }

        /// <summary>Moves every carried battery into the generator. Returns how many went in.</summary>
        public int InstallBatteries()
        {
            int n = Batteries;
            BatteriesInstalled += n;
            Batteries = 0;
            Changed?.Invoke();
            return n;
        }

        public bool UseMedicine()
        {
            if (Medicines <= 0) return false;
            Medicines--;
            MedicinesUsed++;
            Changed?.Invoke();
            return true;
        }

        public void Snapshot()
        {
            _snapBatteries = Batteries; _snapInstalled = BatteriesInstalled; _snapMeds = Medicines; _snapUsed = MedicinesUsed;
            // the section start is also the Continue point, so the items carried into it are saved with it
            PlayerPrefs.SetString(SaveKey, Batteries + "," + BatteriesInstalled + "," + Medicines + "," + MedicinesUsed);
            PlayerPrefs.Save();
        }

        private const string SaveKey = "FE_ConfinedInventory";

        /// <summary>Continue: puts back the items carried into the saved section. False if nothing was saved.</summary>
        public bool LoadSaved()
        {
            string[] v = PlayerPrefs.GetString(SaveKey, "").Split(',');
            if (v.Length != 4) return false;
            int.TryParse(v[0], out int b); int.TryParse(v[1], out int bi); int.TryParse(v[2], out int m); int.TryParse(v[3], out int mu);
            Batteries = b; BatteriesInstalled = bi; Medicines = m; MedicinesUsed = mu;
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// Continue at the bunker or later: the battery tunnels are behind the player and cannot be searched again,
        /// so the player always carries enough batteries for the generator.
        /// </summary>
        public void TopUpBatteries()
        {
            if (Batteries + BatteriesInstalled >= batteriesNeeded) return;
            Batteries = batteriesNeeded - BatteriesInstalled;
            Changed?.Invoke();
        }

        public void RestoreSnapshot()
        {
            Batteries = _snapBatteries; BatteriesInstalled = _snapInstalled; Medicines = _snapMeds; MedicinesUsed = _snapUsed;
            Changed?.Invoke();
        }
    }
}
