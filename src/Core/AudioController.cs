using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace DeskFocus.Core
{
    public static class AudioController
    {
        private const uint DEVICE_STATE_ACTIVE = 0x00000001;
        private const uint CLSCTX_ALL = 23;
        private static readonly Guid IID_IAudioSessionManager2 = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");

        private enum EDataFlow
        {
            eRender = 0,
            eCapture = 1,
            eAll = 2
        }

        [ComImport]
        [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorComObject
        {
        }

        [ComImport]
        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig]
            int EnumAudioEndpoints(EDataFlow dataFlow, uint dwStateMask, out IMMDeviceCollection ppDevices);
        }

        [ComImport]
        [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            [PreserveSig]
            int GetCount(out uint pcDevices);

            [PreserveSig]
            int Item(uint nDevice, out IMMDevice ppDevice);
        }

        [ComImport]
        [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig]
            int Activate(ref Guid iid, uint dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        }

        [ComImport]
        [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionManager2
        {
            [PreserveSig]
            int GetAudioSessionControl(IntPtr audioSessionGuid, uint streamFlags, out IntPtr sessionControl);

            [PreserveSig]
            int GetSimpleAudioVolume(IntPtr audioSessionGuid, uint streamFlags, out IntPtr audioVolume);

            [PreserveSig]
            int GetSessionEnumerator(out IAudioSessionEnumerator sessionEnum);
        }

        [ComImport]
        [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionEnumerator
        {
            [PreserveSig]
            int GetCount(out int sessionCount);

            [PreserveSig]
            int GetSession(int sessionIndex, out IAudioSessionControl session);
        }

        [ComImport]
        [Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl
        {
            [PreserveSig]
            int GetState(out int pRetVal);
        }

        [ComImport]
        [Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl2
        {
            [PreserveSig] int GetState(out int pRetVal);
            [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string value, ref Guid eventContext);
            [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string value, ref Guid eventContext);
            [PreserveSig] int GetGroupingParam(out Guid pRetVal);
            [PreserveSig] int SetGroupingParam(ref Guid @override, ref Guid eventContext);
            [PreserveSig] int RegisterAudioSessionNotification(IntPtr newNotifications);
            [PreserveSig] int UnregisterAudioSessionNotification(IntPtr newNotifications);
            [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig] int GetProcessId(out uint pRetVal);
            [PreserveSig] int IsSystemSoundsSession();
            [PreserveSig] int SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
        }

        [ComImport]
        [Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISimpleAudioVolume
        {
            [PreserveSig]
            int SetMasterVolume(float fLevel, ref Guid eventContext);

            [PreserveSig]
            int GetMasterVolume(out float pfLevel);

            [PreserveSig]
            int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid eventContext);

            [PreserveSig]
            int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
        }

        public static List<HiddenAudioRecord> MuteProcesses(HashSet<int> targetPids)
        {
            List<HiddenAudioRecord> records = new List<HiddenAudioRecord>();
            if (targetPids == null || targetPids.Count == 0) return records;

            Dictionary<int, bool> recordedPids = new Dictionary<int, bool>();
            IMMDeviceEnumerator enumerator = null;
            IMMDeviceCollection collection = null;

            try
            {
                enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
                if (enumerator.EnumAudioEndpoints(EDataFlow.eRender, DEVICE_STATE_ACTIVE, out collection) != 0 || collection == null)
                {
                    return records;
                }

                uint deviceCount;
                if (collection.GetCount(out deviceCount) != 0) return records;

                Guid emptyContext = Guid.Empty;
                for (uint d = 0; d < deviceCount; d++)
                {
                    IMMDevice device = null;
                    object mgrObj = null;
                    IAudioSessionManager2 mgr = null;
                    IAudioSessionEnumerator sessionEnum = null;
                    try
                    {
                        if (collection.Item(d, out device) != 0 || device == null) continue;
                        Guid iid = IID_IAudioSessionManager2;
                        if (device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out mgrObj) != 0 || mgrObj == null) continue;

                        mgr = mgrObj as IAudioSessionManager2;
                        if (mgr == null) continue;
                        if (mgr.GetSessionEnumerator(out sessionEnum) != 0 || sessionEnum == null) continue;

                        int sessionCount;
                        if (sessionEnum.GetCount(out sessionCount) != 0) continue;

                        for (int s = 0; s < sessionCount; s++)
                        {
                            IAudioSessionControl ctrl = null;
                            try
                            {
                                if (sessionEnum.GetSession(s, out ctrl) != 0 || ctrl == null) continue;
                                IAudioSessionControl2 ctrl2 = ctrl as IAudioSessionControl2;
                                ISimpleAudioVolume vol = ctrl as ISimpleAudioVolume;
                                if (ctrl2 == null || vol == null) continue;

                                uint pidUint;
                                if (ctrl2.GetProcessId(out pidUint) != 0) continue;
                                int pid = (int)pidUint;
                                if (!targetPids.Contains(pid)) continue;

                                bool wasMuted;
                                if (vol.GetMute(out wasMuted) != 0) wasMuted = false;

                                if (!recordedPids.ContainsKey(pid))
                                {
                                    recordedPids[pid] = wasMuted;
                                }
                                else if (!wasMuted)
                                {
                                    // If any session for this PID was unmuted, we should unmute on restore
                                    recordedPids[pid] = false;
                                }

                                if (!wasMuted)
                                {
                                    vol.SetMute(true, ref emptyContext);
                                }
                            }
                            finally
                            {
                                if (ctrl != null) Marshal.ReleaseComObject(ctrl);
                            }
                        }
                    }
                    catch
                    {
                    }
                    finally
                    {
                        if (sessionEnum != null) Marshal.ReleaseComObject(sessionEnum);
                        if (mgr != null) Marshal.ReleaseComObject(mgr);
                        else if (mgrObj != null) Marshal.ReleaseComObject(mgrObj);
                        if (device != null) Marshal.ReleaseComObject(device);
                    }
                }
            }
            catch
            {
            }
            finally
            {
                if (collection != null) Marshal.ReleaseComObject(collection);
                if (enumerator != null) Marshal.ReleaseComObject(enumerator);
            }

            foreach (KeyValuePair<int, bool> kvp in recordedPids)
            {
                records.Add(new HiddenAudioRecord
                {
                    Pid = kvp.Key,
                    WasAlreadyMuted = kvp.Value
                });
            }

            return records;
        }

        public static int RestoreAudio(IEnumerable<HiddenAudioRecord> records)
        {
            if (records == null) return 0;

            HashSet<int> pidsToUnmute = new HashSet<int>();
            foreach (HiddenAudioRecord rec in records)
            {
                if (rec != null && !rec.WasAlreadyMuted)
                {
                    pidsToUnmute.Add(rec.Pid);
                }
            }

            if (pidsToUnmute.Count == 0) return 0;

            int unmutedCount = 0;
            IMMDeviceEnumerator enumerator = null;
            IMMDeviceCollection collection = null;

            try
            {
                enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
                if (enumerator.EnumAudioEndpoints(EDataFlow.eRender, DEVICE_STATE_ACTIVE, out collection) != 0 || collection == null)
                {
                    return 0;
                }

                uint deviceCount;
                if (collection.GetCount(out deviceCount) != 0) return 0;

                Guid emptyContext = Guid.Empty;
                for (uint d = 0; d < deviceCount; d++)
                {
                    IMMDevice device = null;
                    object mgrObj = null;
                    IAudioSessionManager2 mgr = null;
                    IAudioSessionEnumerator sessionEnum = null;
                    try
                    {
                        if (collection.Item(d, out device) != 0 || device == null) continue;
                        Guid iid = IID_IAudioSessionManager2;
                        if (device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out mgrObj) != 0 || mgrObj == null) continue;

                        mgr = mgrObj as IAudioSessionManager2;
                        if (mgr == null) continue;
                        if (mgr.GetSessionEnumerator(out sessionEnum) != 0 || sessionEnum == null) continue;

                        int sessionCount;
                        if (sessionEnum.GetCount(out sessionCount) != 0) continue;

                        for (int s = 0; s < sessionCount; s++)
                        {
                            IAudioSessionControl ctrl = null;
                            try
                            {
                                if (sessionEnum.GetSession(s, out ctrl) != 0 || ctrl == null) continue;
                                IAudioSessionControl2 ctrl2 = ctrl as IAudioSessionControl2;
                                ISimpleAudioVolume vol = ctrl as ISimpleAudioVolume;
                                if (ctrl2 == null || vol == null) continue;

                                uint pidUint;
                                if (ctrl2.GetProcessId(out pidUint) != 0) continue;
                                int pid = (int)pidUint;
                                if (!pidsToUnmute.Contains(pid)) continue;

                                if (vol.SetMute(false, ref emptyContext) == 0)
                                {
                                    unmutedCount++;
                                }
                            }
                            finally
                            {
                                if (ctrl != null) Marshal.ReleaseComObject(ctrl);
                            }
                        }
                    }
                    catch
                    {
                    }
                    finally
                    {
                        if (sessionEnum != null) Marshal.ReleaseComObject(sessionEnum);
                        if (mgr != null) Marshal.ReleaseComObject(mgr);
                        else if (mgrObj != null) Marshal.ReleaseComObject(mgrObj);
                        if (device != null) Marshal.ReleaseComObject(device);
                    }
                }
            }
            catch
            {
            }
            finally
            {
                if (collection != null) Marshal.ReleaseComObject(collection);
                if (enumerator != null) Marshal.ReleaseComObject(enumerator);
            }

            return unmutedCount;
        }
    }
}
