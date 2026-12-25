using CCD.Enum;
using NvAPIWrapper;
using NvAPIWrapper.Display;
using NvAPIWrapper.GPU;
using NvAPIWrapper.Native;
using NvAPIWrapper.Native.Display.Structures;
using NvAPIWrapper.Native.Interfaces.Display;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;

namespace AutoActions.Displays
{
    public class DisplayManagerNvidia : DisplayManagerBase
    {
        public override GraphicsCardType GraphicsCardType => GraphicsCardType.NVIDIA;

        internal DisplayManagerNvidia() :base()
        {
            NVIDIA.Initialize();
        }

        public HDRColorData GetHDRColorData(bool enableHDR)
        {
            NvAPIWrapper.Native.Display.ColorDataHDRMode hdrMode = enableHDR ? NvAPIWrapper.Native.Display.ColorDataHDRMode.UHDA : NvAPIWrapper.Native.Display.ColorDataHDRMode.Off;
            return  new HDRColorData(hdrMode, default, NvAPIWrapper.Native.Display.ColorDataFormat.Auto, NvAPIWrapper.Native.Display.ColorDataDynamicRange.Auto);

        }
        public override List<Display> GetActiveMonitors()
        { 
            var displays = base.GetActiveMonitors();
            foreach (var display in displays)
            {
                try
                {
                    display.Tag = NvAPIWrapper.Native.DisplayApi.GetDisplayIdByDisplayName(display.Name);
                }
                catch
                {
                    // Non-NVIDIA displays on hybrid/Optimus systems throw from NvAPI; leave Tag null.
                    display.Tag = null;
                }
            }
            return displays;
        }


        public override void SetColorDepth(Display display, ColorDepth colorDepth)
        {
            if (display == null)
                throw new ArgumentNullException(nameof(display));

            uint nvidiaDisplayId;
            if (display.Tag is uint tagId)
            {
                nvidiaDisplayId = tagId;
            }
            else if (!string.IsNullOrEmpty(display.Name))
            {
                nvidiaDisplayId = NvAPIWrapper.Native.DisplayApi.GetDisplayIdByDisplayName(display.Name);
                display.Tag = nvidiaDisplayId;
            }
            else
            {
                throw new InvalidOperationException($"Display '{display.Name}' is not backed by an NVIDIA display ID.");
            }

            DisplayDevice nvidiaDisplay = new DisplayDevice(nvidiaDisplayId);
            NvAPIWrapper.Native.Display.ColorDataDepth nvColorDepth = colorDepth.ConvertNvidiaColorDepth();
            ColorData colorData = new ColorData(nvidiaDisplay.CurrentColorData.ColorFormat, nvidiaDisplay.CurrentColorData.Colorimetry, nvidiaDisplay.CurrentColorData.DynamicRange, nvColorDepth, nvidiaDisplay.CurrentColorData.SelectionPolicy, nvidiaDisplay.CurrentColorData.DesktopColorDepth);
            nvidiaDisplay.SetColorData(colorData);
        }
    }

}
