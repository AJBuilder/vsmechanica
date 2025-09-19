using HarmonyLib;
using Mechanica.Block;
using Mechanica.Content;
using Mechanica.Interfaces;
using ProtoBuf;
using System;
using System.Collections.Generic;
using System.ComponentModel.Design;
using System.Linq;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.Client.NoObf;
using Vintagestory.GameContent.Mechanics;

namespace Mechanica
{
    public class BeltSystemPacket
    {
        public long id;
        public float speed;
        public string type;
    }

    [ProtoContract]
    public class MPBeltSystem : IMPAttachment, IRenderer
    {
        ICoreAPI api;
        IServerNetworkChannel channel;
        BeltsModSystem manager;

        MeshData beltMesh;
        MeshRef beltMeshRef;
        Matrixf meshMat = new Matrixf();
        BeltType type;
        float speed;

        /// <summary>
        /// Devices are in the order that they are connected.
        /// Order is clockwise facing the most positive axis.
        /// </summary>
        public List<IBeltAttachable> attachmentPoints;

        [ProtoMember(1)]
        public long Id { get; }

        [ProtoMember(2)]
        public BeltType Type => type;

        [ProtoMember(3)]
        public float Speed => speed;

        public Vec3f Position
        {
            get
            {
                Vec3f sum = new Vec3f();
                foreach (var ap in attachmentPoints)
                {
                    sum += ap.PointOfAttachment;
                }
                return sum / attachmentPoints.Count;
            }
        }

        /// <summary>
        /// Consider 1 to be 100% tighness/tension, so friction force is at 100%.
        /// A value of 0.5 would mean that the max torque applied to each connector to/from 
        /// the belt would be half.
        /// </summary>
        [ProtoMember(4)]
        public float Tightness { get; set; }

        /// <summary>
        /// The last tick that the torques were calculated for.
        /// </summary>
        long lastTick = 0;
        public Dictionary<IBeltAttachable, float> receivedTorques = new Dictionary<IBeltAttachable, float>();

        public double RenderOrder
        {
            get
            {
                return 0.5;
            }
        }
        public int RenderRange
        {
            get { return 100; }
        }

        public MPBeltSystem(ICoreAPI api, long id, BeltType type, IServerNetworkChannel channel, IEnumerable<IBeltAttachable> attachments=null)
        {
            this.api = api;
            manager = api.ModLoader.GetModSystem<BeltsModSystem>();
            Id = id;
            this.type = type;
            if (attachments != null)
            {
                attachmentPoints = new List<IBeltAttachable>(attachments);
            }
            else
            {
                attachmentPoints = new List<IBeltAttachable> ();
            }
                this.channel = channel;
            this.speed = 0;
            Tightness = 1;
            if (api is ICoreClientAPI capi)
            {
                UpdateMesh();
                capi.Event.RegisterRenderer(this, EnumRenderStage.Opaque);
            }


        }

        public void UpdateMesh()
        {
            ICoreClientAPI capi = api as ICoreClientAPI;
            MeshData beltMesh = new MeshData();
            for (var ap = 0; ap < attachmentPoints.Count; ap++)
            {
                var start = attachmentPoints[ap].PointOfAttachment;
                var end = attachmentPoints[ap+1].PointOfAttachment;

                Vec3f direction = end - start;
                float length = direction.Length();
                direction.Normalize();

                // Calculate rotation: align the local forward (0, 0, 1) with the direction
                // We can use quaternion or matrix math, but since VS uses Euler angles:
                float pitch = (float)Math.Asin(-direction.Y); // Up/down tilt
                float yaw = (float)Math.Atan2(direction.X, direction.Z); // Left/right rotation

                // Midpoint for translation
                Vec3f center = (start + end) / 2f;

                var transform = new ModelTransform
                {
                    Translation = center,
                    Rotation = new Vec3f(pitch * GameMath.RAD2DEG, yaw * GameMath.RAD2DEG, 0),
                    ScaleXYZ = new Vec3f(1, 1, length),
                    Origin = new Vec3f(0.5f, 0.5f, 0.5f) // Assuming the original segment is centered at (0.5, 0.5, 0.5)
                };
                transform.EnsureDefaultValues();
                beltMesh.AddMeshData(beltMesh.Clone().ModelTransform(transform));
            }
            if (beltMeshRef != null)
            {
                capi.Render.UpdateMesh(beltMeshRef, beltMesh);
            }
            else
            {
                this.beltMeshRef = capi.Render.UploadMesh(beltMesh);
            }
        }

        public float CalculateTorque(long tick, IBeltAttachable attachment)
        {
            if (tick != lastTick)
            {
                var points = attachmentPoints;
                float sumTorqueOnBelt = 0f;
                float lengthOfBelt = 0f;
                for (int i = 0; i < attachmentPoints.Count; i++)
                {
                    var beforePoint = i == 0 ? attachmentPoints.Last() : attachmentPoints[i - 1];
                    var curPoint = attachmentPoints[i];
                    var afterPoint = i == attachmentPoints.Count - 1 ? attachmentPoints.First() : attachmentPoints[i + 1];

                    /// Calculate the angle the belt takes around this point in radians.
                    /// Consider each point a point of a bounding box polygon. This angle is the internal angle.
                    var devPos = curPoint.PointOfAttachment;
                    var v1 = beforePoint.PointOfAttachment - devPos;
                    var v2 = afterPoint.PointOfAttachment - devPos;

                    float dot = v1.X * v2.X + v1.Y * v2.Y + v1.Z * v2.Z;
                    float len1 = (float)Vec3f.Zero.DistanceTo(v1);
                    float len2 = (float)Vec3f.Zero.DistanceTo(v2);
                    float angleRadians = (float)Math.Acos(dot / (len1 * len2));
                    lengthOfBelt += len2;

                    // At 180 degrees, we have 0% contact. At 0/360, we have 50%
                    var percentAreaContact = (float)(0.5f * Math.Abs(angleRadians - Math.PI) / Math.PI);
                    var torqueBeforeSlip = percentAreaContact * curPoint.CoefficientOfFriction * Tightness;

                    var relativeSpeed = (curPoint.Speed * curPoint.RadiusOfAttachment) - Speed;
                    var torque = Math.Clamp(-relativeSpeed, -torqueBeforeSlip, torqueBeforeSlip);
                    receivedTorques[curPoint] = torque;
                    sumTorqueOnBelt += torque;
                }
                speed += sumTorqueOnBelt;
                lastTick = tick;
            }
            return receivedTorques.GetValueOrDefault(attachment);
        }

        public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
        {
            if (stage == EnumRenderStage.Opaque)
            {
                ICoreClientAPI capi = api as ICoreClientAPI;
                IRenderAPI rpi = capi.Render;
                IClientWorldAccessor worldAccess = capi.World;
                Vec3d camPos = worldAccess.Player.Entity.CameraPos;
                var pos = Position;

                rpi.GlDisableCullFace();
                IStandardShaderProgram prog = rpi.PreparedStandardShader((int)pos.X, (int)pos.Y, (int)pos.Z);

                prog.ViewMatrix = rpi.CameraMatrixOriginf;
                prog.ModelMatrix = meshMat
                    .Identity()
                    .Translate(pos.X - camPos.X, pos.Y - camPos.Y, pos.Z - camPos.Z)
                    //.Translate(0.5f, 0.5f, 0.5f)
                    //.RotateY(rotY + GameMath.PI)
                    //.Translate(-0.5f, -0.5, -0.5f)
                    //.Translate(0.5f, 0.35f, 1 / 16f + 0.03f)
                    //.Scale(0.45f * QuadWidth, 0.45f * QuadHeight, 0.45f * QuadWidth)
                    .Values
                ;
                capi.Render.RenderMesh(beltMeshRef);
                prog.Stop();
                capi.Render.GlEnableCullFace();
            }


        }

        public void UpdateFromPacket(BeltSystemPacket packet)
        {
            speed = packet.speed;
            if (type.name != packet.type)
            {
                if (!manager.BeltTypes.TryGetValue(packet.type, out type))
                {
                    api.Logger.Error("[Mechanica] Belt system packet contained a belt type that isn't registered?");
                }
            }
        }
        public void Dispose()
        {
            if (api is ICoreClientAPI capi)
            {
                capi.Event.UnregisterRenderer(this, EnumRenderStage.Opaque);
            }
            this.beltMesh?.Dispose();
            this.beltMeshRef?.Dispose();
            foreach(var ap in attachmentPoints)
            {
                ap.Detach(this);
            }
        }

        public void OnAttach(IAcceptsMPAttachments device)
        {
            attachmentPoints.Add(device as IBeltAttachable);
        }

        public void OnDettach(IAcceptsMPAttachments device)
        {
            attachmentPoints.Remove(device as IBeltAttachable);
            if(attachmentPoints.Count == 0)
            {
                manager.RemoveSystem(Id);
            }
        }
        public void SetPositionInSystem(IBeltAttachable attachTo, int position)
        {
            int currentIndex = GetPositionInSystem(attachTo);
            if (currentIndex != -1)
            {
                // Remove the existing item first
                attachmentPoints.RemoveAt(currentIndex);

                // Adjust position if needed, since list size has changed
                if (position > currentIndex) position--;
                attachmentPoints.Insert(position, attachTo);
            }
        }
        public int GetPositionInSystem(IBeltAttachable device)
        {
            return attachmentPoints.IndexOf(device);
        }

        public void BroadcastUpdate()
        {
            channel.BroadcastPacket(new BeltSystemPacket { id = Id, speed=speed, type=Type.name});
        }
    }

    public class BeltType
    {
        public ICoreAPI api;

        public string name;
        public AssetLocation segmentLocation;
        public MeshData segmentMesh; // A mesh of length 1 and width 1

        public BeltType(ICoreAPI api, string name, AssetLocation segmentLocation = null)
        {
            this.api = api;
            this.name = name;
            this.segmentLocation = segmentLocation;
        }
    }


    public class BeltsModSystem : ModSystem
    {

        ICoreAPI Api;
        IClientNetworkChannel clientNwChannel;
        IServerNetworkChannel serverNwChannel;

        static string nwChannelName = "vsbeltsystems";
        long nextSysId = 0;
        Dictionary<long, MPBeltSystem> beltSystems = new Dictionary<long, MPBeltSystem>();
        Dictionary<string, BeltType> beltTypes = new Dictionary<string, BeltType>();
        ContainedTextureSource beltTextures;

        public Dictionary<string, BeltType> BeltTypes => beltTypes;

        public override void Start(ICoreAPI api)
        {
            base.Start(api);
            this.Api = api;

            if (api is ICoreClientAPI capi)
            {
                clientNwChannel =
                    ((ICoreClientAPI)api).Network.RegisterChannel(nwChannelName)
                    .RegisterMessageType(typeof(BeltSystemPacket))
                    .SetMessageHandler<BeltSystemPacket>(OnPacket)
                ;
            }
            else
            {
                serverNwChannel =
                    ((ICoreServerAPI)api).Network.RegisterChannel(nwChannelName)
                    .RegisterMessageType(typeof(BeltSystemPacket))
                ;
            }

            RegisterBeltType(new BeltType(Api, "default", new AssetLocation("mechanica:shapes/belt.json")));
            api.RegisterItemClass("ItemMPBelt", typeof(ItemMPBelt));
        }

        public override void StartClientSide(ICoreClientAPI api)
        {
            base.StartClientSide(api);
            foreach (var beltType in beltTypes.Values)
            {
                try
                {
                    Shape shape = Vintagestory.API.Common.Shape.TryGet(api, beltType.segmentLocation);
                    beltTextures = new ContainedTextureSource(api,
                                                              api.BlockTextureAtlas,
                                                              shape.Textures,
                                                              string.Format($"For render of belt type {beltType.name}"));
                    api.Tesselator.TesselateShape("belt-" + beltType.name, shape, out beltType.segmentMesh, beltTextures);
                }
                catch
                {
                    api.Logger.Error($"[Mechanica] Failed to build segment mesh for belt type {beltType.name}.");
                }
            }
        }

        public void OnPacket(BeltSystemPacket packet)
        {
            if(beltSystems.TryGetValue(packet.id, out MPBeltSystem system))
            {
                system.UpdateFromPacket(packet);
            }
        }

        public MPBeltSystem CreateSystem(string type)
        {
            var newSys = new MPBeltSystem(Api, nextSysId++, beltTypes.TryGetValue(type ?? "default", out var value) ? value : beltTypes["default"], serverNwChannel);
            beltSystems[newSys.Id] = newSys;
            return newSys;
        }
            
        public MPBeltSystem GetSystem(long id)
        {
            if (beltSystems.TryGetValue(id, out MPBeltSystem system))
            {
                return system;
            }
            return null;
        }

        public MPBeltSystem GetOrCreateSystem(long id, string type=null)
        {
            var system = GetSystem(id);
            if (system == null)
            {
                return CreateSystem(type);
            }
            return system;
        }
        
        public void RemoveSystem(long id)
        {
            if (beltSystems.Remove(id, out var sys))
            {
                sys.Dispose();
            }
        }

        public void RegisterBeltType(BeltType belt)
        {
            beltTypes[belt.name] = belt;
        }

        public override bool ShouldLoad(EnumAppSide side)
        {
            return false;
        }

    }
}
