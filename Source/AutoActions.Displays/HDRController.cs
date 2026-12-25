using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using System.Runtime.InteropServices;
using System.Drawing;

namespace AutoActions.Displays
{
    public static class HDRController
    {

        readonly static object _dllLock = new object();

        [DllImport("HDRController.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern void SetGlobalHDRState([MarshalAs(UnmanagedType.I1)] bool enabled);

        [DllImport("HDRController.dll", CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool GetGlobalHDRState();

        [DllImport("HDRController.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern void SetHDRState(UInt32 uid, [MarshalAs(UnmanagedType.I1)] bool enabled);

        [DllImport("HDRController.dll", CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool GetHDRState(UInt32 uid);

        [DllImport("HDRController.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern UInt32 GetUID(UInt32 id);
        
        [DllImport("HDRController.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern UInt32 GetColorDepth(UInt32 uid);

        [DllImport("HDRController.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern void SetColorDepth(UInt32 uid, UInt32 colorDepth);

    }
}
