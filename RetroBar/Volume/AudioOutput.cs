using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace RetroBar.Volume
{
    /// <summary>
    /// A device that plays sound, such as speakers or a headset.
    /// </summary>
    internal sealed class AudioOutput
    {
        private const int Render = 0;
        private const int ActiveState = 1;
        private const int ReadAccess = 0;
        private const int AllContexts = 0x17;
        private const ushort TextType = 31;

        // Console, multimedia and communications. Programs can ask for the default device of each.
        private static readonly int[] Roles = { 0, 1, 2 };

        private static readonly Guid EndpointVolumeId = typeof(IAudioEndpointVolume).GUID;

        private static IMMDeviceEnumerator _enumerator;

        private readonly IMMDevice _device;
        private IAudioEndpointVolume _volume;

        private AudioOutput(IMMDevice device)
        {
            _device = device;
            device.GetId(out string id);
            Id = id;
        }

        public string Id { get; }

        /// <summary>
        /// The volume, from 0 to 100.
        /// </summary>
        public double Volume
        {
            get
            {
                Endpoint.GetMasterVolumeLevelScalar(out float level);
                return Math.Round(level * 100);
            }
            set
            {
                Guid context = Guid.Empty;
                Endpoint.SetMasterVolumeLevelScalar((float)(Math.Clamp(value, 0, 100) / 100), ref context);
            }
        }

        public bool IsMuted
        {
            get
            {
                Endpoint.GetMute(out bool isMuted);
                return isMuted;
            }
            set
            {
                Guid context = Guid.Empty;
                Endpoint.SetMute(value, ref context);
            }
        }

        private IAudioEndpointVolume Endpoint
        {
            get
            {
                if (_volume == null)
                {
                    Guid id = EndpointVolumeId;
                    _device.Activate(ref id, AllContexts, IntPtr.Zero, out object volume);
                    _volume = (IAudioEndpointVolume)volume;
                }

                return _volume;
            }
        }

        /// <summary>
        /// Gets the name that Windows shows, such as "Speakers (Realtek USB Audio)".
        /// </summary>
        public string GetName()
        {
            _device.OpenPropertyStore(ReadAccess, out IPropertyStore properties);
            PropertyKey key = new PropertyKey { Format = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Id = 14 };
            properties.GetValue(ref key, out PropertyValue value);

            try
            {
                return value.Type == TextType ? Marshal.PtrToStringUni(value.Pointer) : string.Empty;
            }
            finally
            {
                PropVariantClear(ref value);
            }
        }

        /// <summary>
        /// Gets the device that programs use. Throws a COMException if there is none.
        /// </summary>
        public static AudioOutput GetDefault()
        {
            try
            {
                Enumerator.GetDefaultAudioEndpoint(Render, Roles[1], out IMMDevice device);
                return new AudioOutput(device);
            }
            catch
            {
                // To have a new one if this is because Windows Audio was restarted
                _enumerator = null;
                throw;
            }
        }

        /// <summary>
        /// Gets all devices that are connected and turned on.
        /// </summary>
        public static List<AudioOutput> GetAll()
        {
            List<AudioOutput> outputs = new List<AudioOutput>();
            Enumerator.EnumAudioEndpoints(Render, ActiveState, out IMMDeviceCollection devices);
            devices.GetCount(out uint count);

            for (uint i = 0; i < count; i++)
            {
                devices.Item(i, out IMMDevice device);
                outputs.Add(new AudioOutput(device));
            }

            return outputs;
        }

        /// <summary>
        /// Makes programs use this device. Windows has no documented way for this, but this one has been the same since Windows 7.
        /// </summary>
        public void MakeDefault()
        {
            IPolicyConfig config = (IPolicyConfig)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9"), true));

            foreach (int role in Roles)
            {
                config.SetDefaultEndpoint(Id, role);
            }
        }

        private static IMMDeviceEnumerator Enumerator => _enumerator ??=
            (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"), true));

        #region Windows
        // The methods have to be in this order. Those that come after the last one used are left out.

        [DllImport("ole32.dll")]
        private static extern int PropVariantClear(ref PropertyValue value);

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey
        {
            public Guid Format;
            public int Id;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyValue
        {
            public ushort Type;
            private readonly ushort _reserved1;
            private readonly ushort _reserved2;
            private readonly ushort _reserved3;
            public IntPtr Pointer;
            private readonly IntPtr _rest;
        }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            void EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);

            void GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            void GetCount(out uint count);

            void Item(uint index, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            void Activate(ref Guid interfaceId, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);

            void OpenPropertyStore(int access, out IPropertyStore properties);

            void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            void GetCount(out uint count);

            void GetAt(uint index, out PropertyKey key);

            void GetValue(ref PropertyKey key, out PropertyValue value);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            void RegisterControlChangeNotify(IntPtr callback);

            void UnregisterControlChangeNotify(IntPtr callback);

            void GetChannelCount(out uint count);

            void SetMasterVolumeLevel(float level, ref Guid context);

            void SetMasterVolumeLevelScalar(float level, ref Guid context);

            void GetMasterVolumeLevel(out float level);

            void GetMasterVolumeLevelScalar(out float level);

            void SetChannelVolumeLevel(uint channel, float level, ref Guid context);

            void SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);

            void GetChannelVolumeLevel(uint channel, out float level);

            void GetChannelVolumeLevelScalar(uint channel, out float level);

            void SetMute([MarshalAs(UnmanagedType.Bool)] bool isMuted, ref Guid context);

            void GetMute([MarshalAs(UnmanagedType.Bool)] out bool isMuted);
        }

        [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPolicyConfig
        {
            void GetMixFormat();

            void GetDeviceFormat();

            void ResetDeviceFormat();

            void SetDeviceFormat();

            void GetProcessingPeriod();

            void SetProcessingPeriod();

            void GetShareMode();

            void SetShareMode();

            void GetPropertyValue();

            void SetPropertyValue();

            void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
        }
        #endregion
    }
}
