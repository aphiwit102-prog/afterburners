using System;
using GTA;
using GTA.Native;
using GTA.Math;

namespace Afterburners
{
    public class Afterburners : Script
    {
        #region Constant Vars
        /// <summary>
        /// Scale of afterburners.
        /// </summary>
        public static readonly float Scale = 1.0f;

        /// <summary>
        /// Scale of the rocket style flame (style 2).
        /// </summary>
        public static readonly float RocketScale = 1.0f;

        /// <summary>
        /// Default flame style: 1 = normal afterburner (blue/purple), 2 = rocket boost flame (Voltic rocket).
        /// </summary>
        public static readonly int DefaultStyle = 1;

        /// <summary>
        /// Model/spawn names that always use style 1 (overrides DefaultStyle).
        /// </summary>
        public readonly string[] Style1Vehicles = new string[] {
        };

        /// <summary>
        /// Model/spawn names that always use style 2 (overrides DefaultStyle).
        /// </summary>
        public readonly string[] Style2Vehicles = new string[] {
        };

        /// <summary>
        /// Left afterburner relative offset.
        /// </summary>
        public static readonly Vector3 LeftOffset = new Vector3(-0.0f, -0f, 0.0f);

        /// <summary>
        /// Right afterburner relative offset.
        /// </summary>
        public static readonly Vector3 RightOffset = new Vector3(0.0f, -0f, 0.0f);

        /// <summary>
        /// Always get afterburners (model/spawn names), even if the automatic check below says no.
        /// </summary>
        public readonly string[] Vehicles = new string[] {
            "lazer", "darkstar", "j20", "su57", "f22a", "bcps"
        };

        /// <summary>
        /// Never get afterburners from this script (model/spawn names), e.g. jets that already have their own flame.
        /// </summary>
        public readonly string[] Excluded = new string[] {
            "f35a"
        };

        // Every other plane is checked automatically: it gets afterburners when it has
        // both "exhaust" and "exhaust_2" bones. Up to 4 exhausts are used
        // (bones "exhaust", "exhaust_2", "exhaust_3", "exhaust_4").

#endregion

        /// <summary>
        /// Player vehicle
        /// </summary>
        private PlayerVehicle mainVehicle;

        private readonly System.Collections.Generic.HashSet<int> includeHashes = new System.Collections.Generic.HashSet<int>();
        private readonly System.Collections.Generic.HashSet<int> excludeHashes = new System.Collections.Generic.HashSet<int>();
        private readonly System.Collections.Generic.HashSet<int> style1Hashes = new System.Collections.Generic.HashSet<int>();
        private readonly System.Collections.Generic.HashSet<int> style2Hashes = new System.Collections.Generic.HashSet<int>();
        private int lastCheckedHandle = -1;
        private bool lastCheckedResult = false;

        /// <summary>
        /// Initialize the script
        /// </summary>
        public Afterburners()
        {
            foreach (var name in Vehicles) includeHashes.Add(Game.GenerateHash(name.ToLower()));
            foreach (var name in Excluded) excludeHashes.Add(Game.GenerateHash(name.ToLower()));
            foreach (var name in Style1Vehicles) style1Hashes.Add(Game.GenerateHash(name.ToLower()));
            foreach (var name in Style2Vehicles) style2Hashes.Add(Game.GenerateHash(name.ToLower()));
            Tick += OnTick;
        }

        /// <summary>
        /// Flame style for a vehicle model: 1 = afterburner, 2 = rocket boost.
        /// </summary>
        private int StyleFor(int modelHash)
        {
            if (style1Hashes.Contains(modelHash)) return 1;
            if (style2Hashes.Contains(modelHash)) return 2;
            return DefaultStyle == 2 ? 2 : 1;
        }

        /// <summary>
        /// Decide if this vehicle should get afterburners.
        /// </summary>
        private bool ShouldHaveAfterburner(Vehicle veh)
        {
            if (veh.Handle == lastCheckedHandle)
                return lastCheckedResult;

            int hash = veh.Model.Hash;
            bool result;
            if (excludeHashes.Contains(hash))
                result = false;
            else if (includeHashes.Contains(hash))
                result = true;
            else if (!Function.Call<bool>(Hash.IS_THIS_MODEL_A_PLANE, hash))
                result = false;
            else
                result = Function.Call<int>(Hash.GET_ENTITY_BONE_INDEX_BY_NAME, veh, "exhaust") != -1
                      && Function.Call<int>(Hash.GET_ENTITY_BONE_INDEX_BY_NAME, veh, "exhaust_2") != -1;

            lastCheckedHandle = veh.Handle;
            lastCheckedResult = result;
            return result;
        }

        /// <summary>
        /// Tick event
        /// </summary>
        private void OnTick(object sender, EventArgs e)
        {
            var player = Game.Player.Character;

            if (mainVehicle != null && !player.IsInVehicle(mainVehicle.Vehicle))
            {
                mainVehicle.KillAfterburner();
                mainVehicle = default(PlayerVehicle);
            }

            if (!player.IsInVehicle())
                lastCheckedHandle = -1;

            if (player.IsInVehicle())
            {
                Vehicle veh = player.CurrentVehicle;
                if (veh == null || !veh.Exists())
                    return;

                if (mainVehicle != null && veh.IsDriveable)
                    mainVehicle.Update();

                if ((mainVehicle == null || mainVehicle.Handle != veh.Handle) && ShouldHaveAfterburner(veh))
                {
                    mainVehicle = new PlayerVehicle(veh, StyleFor(veh.Model.Hash));
                    mainVehicle.InitializeAfterburner();
                }
            }
        }
    }

    public class PlayerVehicle
    {
        private static readonly string[] ExhaustBones = new string[] { "exhaust", "exhaust_2", "exhaust_3", "exhaust_4" };

        private readonly Vehicle _vehicle;
        private readonly int _style;
        private float _throttle = 0f;
        private readonly System.Collections.Generic.List<LoopedPTFX> _fx = new System.Collections.Generic.List<LoopedPTFX>();

        public Vehicle Vehicle { get { return _vehicle; } }
        public int Handle { get { return _vehicle.Handle; } }

        /// <summary>
        /// Initialize the class
        /// </summary>
        /// <param name="vehicle"></param>
        /// <param name="style">1 = afterburner, 2 = rocket boost</param>
        public PlayerVehicle(Vehicle vehicle, int style)
        {
            _vehicle = vehicle;
            _style = style;
        }

        /// <summary>
        /// Initialize afterburners on entitys exhaust dummies (up to 4)
        /// </summary>
        public void InitializeAfterburner()
        {
            string asset = _style == 2 ? "veh_impexp_rocket" : "core";
            string fxName = _style == 2 ? "veh_rocket_boost" : "veh_exhaust_afterburner";
            float scale = _style == 2 ? Afterburners.RocketScale : Afterburners.Scale;

            for (int i = 0; i < ExhaustBones.Length; i++)
            {
                int bone = Function.Call<int>(Hash.GET_ENTITY_BONE_INDEX_BY_NAME, _vehicle, ExhaustBones[i]);
                if (bone == -1)
                    continue;

                var fx = new LoopedPTFX(asset, fxName);
                if (!fx.IsLoaded)
                    fx.Load();

                Vector3 offset = (i % 2 == 0) ? Afterburners.LeftOffset : Afterburners.RightOffset;
                fx.Start(_vehicle, scale, offset, Vector3.Zero, (Bone)bone);
                Function.Call((Hash)0xDCB194B85EF7B541, fx.Handle, 3000.0f);
                _fx.Add(fx);
            }
        }

        /// <summary>
        /// Kill the afterburner FX
        /// </summary>
        public void KillAfterburner()
        {
            foreach (var fx in _fx)
                fx.Remove();
            _fx.Clear();
        }

        /// <summary>
        /// Update FX based on the throttle input
        /// </summary>
        public void Update()
        {
            // Vehicle.Acceleration reads game memory, which is not available on the iOS port,
            // so read the plane throttle input (control 87) through natives instead.
            float input = Math.Max(
                Function.Call<float>(Hash.GET_CONTROL_NORMAL, 0, 87),
                Function.Call<float>(Hash.GET_DISABLED_CONTROL_NORMAL, 0, 87));
            if (input < 0f) input = 0f;
            if (input > 1f) input = 1f;

            // smooth the value so the flame grows and fades instead of flickering
            _throttle += (input - _throttle) * 0.2f;

            string evolution = _style == 2 ? "boost" : "throttle";
            foreach (var fx in _fx)
                Function.Call(Hash.SET_PARTICLE_FX_LOOPED_EVOLUTION, fx.Handle, evolution, _throttle, 0);
        }
    }

    public class LoopedPTFX
    {
        public int Handle { get; private set; }
        public string AssetName { get; private set; }
        public string FXName { get; private set; }

        /// <summary>
        /// If the particle FX is spawned.
        /// </summary>
        public bool Exists { get { if (Handle == -1) return false; return Function.Call<bool>(Hash.DOES_PARTICLE_FX_LOOPED_EXIST, Handle); } }

        /// <summary>
        /// If the particle FX asset is loaded.
        /// </summary>
        public bool IsLoaded { get { return Function.Call<bool>(Hash.HAS_NAMED_PTFX_ASSET_LOADED, AssetName); } }

        /// <summary>
        /// Initialize the class
        /// </summary>
        /// <param name="assetName"></param>
        /// <param name="fxName"></param>
        public LoopedPTFX(string assetName, string fxName)
        {
            this.Handle = -1;
            this.AssetName = assetName;
            this.FXName = fxName;
        }

        /// <summary>
        /// Load the particle FX asset
        /// </summary>
        public void Load()
        {
            Function.Call(Hash.REQUEST_NAMED_PTFX_ASSET, AssetName);
            int tries = 0;
            while (!Function.Call<bool>(Hash.HAS_NAMED_PTFX_ASSET_LOADED, AssetName) && tries++ < 500)
                Script.Wait(0);
        }

        /// <summary>
        /// Start particle FX on the specified entity.
        /// </summary>
        /// <param name="entity">Entity to attach to.</param>
        /// <param name="scale">Scale of the fx.</param>
        /// <param name="offset">Optional offset.</param>
        /// <param name="rotation">Optional rotation.</param>
        /// <param name="bone">Entity bone.</param>
        public void Start(Entity entity, float scale, Vector3 offset, Vector3 rotation, Bone? bone)
        {
            if (Handle != -1) return;

            Function.Call(Hash.USE_PARTICLE_FX_ASSET, AssetName);

            Handle = bone == null ?
                Function.Call<int>(Hash.START_PARTICLE_FX_LOOPED_ON_ENTITY, FXName,
                entity, offset.X, offset.Y, offset.Z, rotation.X, rotation.Y, rotation.Z, scale, 0, 0, 1) :
                Function.Call<int>(Hash.START_PARTICLE_FX_LOOPED_ON_ENTITY_BONE, FXName,
                entity, offset.X, offset.Y, offset.Z, rotation.X, rotation.Y, rotation.Z, (int)bone, scale, 0, 0, 0);
        }

        /// <summary>
        /// Start particle FX on the specified entity.
        /// </summary>
        /// <param name="entity">Entity to attach to.</param>
        /// <param name="scale">Scale of the fx.</param>
        public void Start(Entity entity, float scale)
        {
            Start(entity, scale, Vector3.Zero, Vector3.Zero, null);
        }

        /// <summary>
        /// Start particle FX at the specified position.
        /// </summary>
        /// <param name="position">Position in world space.</param>
        /// <param name="scale">Scale of the fx.</param>
        /// <param name="rotation">Optional rotation.</param>
        public void Start(Vector3 position, float scale, Vector3 rotation)
        {
            if (Handle != -1) return;

            Function.Call(Hash.USE_PARTICLE_FX_ASSET, AssetName);

            Handle = Function.Call<int>(Hash.START_PARTICLE_FX_LOOPED_AT_COORD, FXName,
             position.X, position.Y, position.Z, rotation.X, rotation.Y, rotation.Z, scale, 0, 0, 0, 0);
        }

        /// <summary>
        /// Start particle FX at the specified position.
        /// </summary>
        /// <param name="position">Position in world space.</param>
        /// <param name="scale">Scale of the fx.</param>
        public void Start(Vector3 position, float scale)
        {
            Start(position, scale, Vector3.Zero);
        }

        /// <summary>
        /// Remove the particle FX
        /// </summary>
        public void Remove()
        {
            if (Handle == -1) return;

            Function.Call(Hash.REMOVE_PARTICLE_FX, Handle, 0);
            Handle = -1;
        }

        /// <summary>
        /// Remove the particle FX in range
        /// </summary>
        public void Remove(Vector3 position, float radius)
        {
            if (Handle == -1) return;

            Function.Call(Hash.REMOVE_PARTICLE_FX_IN_RANGE, position.X, position.Y, position.Z, radius);
            Handle = -1;
        }

        /// <summary>
        /// Unload the loaded particle FX asset
        /// </summary>
        public void Unload()
        {
            if (IsLoaded)
                Function.Call((Hash)0x5F61EBBE1A00F96D, AssetName);
        }
    }
}
