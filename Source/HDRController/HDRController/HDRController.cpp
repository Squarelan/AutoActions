//source https://github.com/thexai/xbmc
/// https://github.com/thexai/xbmc/blob/a4bfd1332e8e363c58842dffbb81b0fca8d29cc8/xbmc/platform/win32/DisplayUtilsWin32.cpp

#define WIN32_LEAN_AND_MEAN      // Exclude rarely-used stuff from Windows headers

#include <windows.h>

#include "HDRController.h"
#include <winuser.h>
#include <winerror.h>
#include <wingdi.h>
#include <dwmapi.h>
#include <stdint.h>
#include <cstring>
#include <vector>

// @todo: Remove this and "SDK_26100.h" when Windows SDK updated to 10.0.26100.0 in builders
#ifndef NTDDI_WIN11_GE // Windows SDK 10.0.26100.0 or newer
#include "SDK_26100.h"
#endif

typedef LONG NTSTATUS;

static bool sysGetVersionExWByRef(OSVERSIONINFOEXW& osVerInfo)
{
	osVerInfo.dwOSVersionInfoSize = sizeof(osVerInfo);
	typedef NTSTATUS(__stdcall* RtlGetVersionPtr)(RTL_OSVERSIONINFOEXW* pOsInfo);
	static HMODULE hNtDll = GetModuleHandleW(L"ntdll.dll");
	if (hNtDll != NULL)
	{
		static RtlGetVersionPtr RtlGetVer = (RtlGetVersionPtr)GetProcAddress(hNtDll, "RtlGetVersion");
		if (RtlGetVer && RtlGetVer(&osVerInfo) == 0)
			return true;
	}
#pragma warning(disable : 4996)
	if (GetVersionExW(reinterpret_cast<OSVERSIONINFOW*>(&osVerInfo)) != 0)
		return true;

	ZeroMemory(&osVerInfo, sizeof(osVerInfo));
	return false;
}

static bool UseNewApi()
{
	OSVERSIONINFOEXW current = {};
	if (!sysGetVersionExWByRef(current))
		return false;

	if (current.dwMajorVersion > 10)
		return true;
	if (current.dwMajorVersion == 10)
	{
		if (current.dwMinorVersion > 0)
			return true;
		if (current.dwBuildNumber >= 26100)
			return true;
	}
	return false;
}

static bool QueryActiveDisplayConfig(
	std::vector<DISPLAYCONFIG_PATH_INFO>& paths,
	std::vector<DISPLAYCONFIG_MODE_INFO>& modes)
{
	LONG result = ERROR_SUCCESS;
	do
	{
		uint32_t pathCount = 0;
		uint32_t modeCount = 0;
		result = GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, &pathCount, &modeCount);
		if (result != ERROR_SUCCESS)
			return false;

		paths.resize(pathCount);
		modes.resize(modeCount);
		result = QueryDisplayConfig(
			QDC_ONLY_ACTIVE_PATHS,
			&pathCount,
			paths.empty() ? nullptr : paths.data(),
			&modeCount,
			modes.empty() ? nullptr : modes.data(),
			nullptr);
		if (result == ERROR_SUCCESS)
		{
			paths.resize(pathCount);
			modes.resize(modeCount);
			return true;
		}
	} while (result == ERROR_INSUFFICIENT_BUFFER);

	paths.clear();
	modes.clear();
	return false;
}

static bool TryGetDisplayTargetIdentifier(UINT32 uid, DISPLAYCONFIG_MODE_INFO& outIdentifier)
{
	std::vector<DISPLAYCONFIG_PATH_INFO> paths;
	std::vector<DISPLAYCONFIG_MODE_INFO> modes;
	if (!QueryActiveDisplayConfig(paths, modes))
		return false;

	for (const auto& mode : modes)
	{
		if (mode.infoType == DISPLAYCONFIG_MODE_INFO_TYPE_TARGET && mode.id == uid)
		{
			outIdentifier = mode;
			return true;
		}
	}
	return false;
}

static UINT32 _GetUID(UINT32 id)
{
	std::vector<DISPLAYCONFIG_PATH_INFO> paths;
	std::vector<DISPLAYCONFIG_MODE_INFO> modes;
	if (!QueryActiveDisplayConfig(paths, modes))
		return 0;

	for (const auto& path : paths)
	{
		if (path.sourceInfo.id == id)
			return path.targetInfo.id;
	}
	return 0;
}

static void SetHDRForTarget(const DISPLAYCONFIG_MODE_INFO& identifier, bool enabled)
{
	// Windows 11 24H2 or newer (SDK 10.0.26100.0)
	if (UseNewApi())
	{
		DISPLAYCONFIG_SET_HDR_STATE setHdrState = {};
		setHdrState.header.type =
			static_cast<DISPLAYCONFIG_DEVICE_INFO_TYPE>(DISPLAYCONFIG_DEVICE_INFO_SET_HDR_STATE);
		setHdrState.header.size = sizeof(setHdrState);
		setHdrState.header.adapterId = identifier.adapterId;
		setHdrState.header.id = identifier.id;
		setHdrState.enableHdr = enabled ? TRUE : FALSE;

		DisplayConfigSetDeviceInfo(&setHdrState.header);
	}
	else // older than Windows 11 24H2
	{
		DISPLAYCONFIG_SET_ADVANCED_COLOR_STATE setColorState = {};
		setColorState.header.type = DISPLAYCONFIG_DEVICE_INFO_SET_ADVANCED_COLOR_STATE;
		setColorState.header.size = sizeof(setColorState);
		setColorState.header.adapterId = identifier.adapterId;
		setColorState.header.id = identifier.id;
		setColorState.enableAdvancedColor = enabled ? TRUE : FALSE;

		DisplayConfigSetDeviceInfo(&setColorState.header);
	}
}

static void SetHDR(UINT32 uid, bool enabled)
{
	DISPLAYCONFIG_MODE_INFO identifier = {};
	if (!TryGetDisplayTargetIdentifier(uid, identifier))
		return;
	SetHDRForTarget(identifier, enabled);
}

static bool GetHDRStatusForTarget(const DISPLAYCONFIG_MODE_INFO& identifier)
{
	bool hdrSupported = false;
	bool hdrEnabled = false;

	// Windows 11 24H2 or newer (SDK 10.0.26100.0)
	if (UseNewApi())
	{
		DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2 getColorInfo2 = {};
		getColorInfo2.header.type = static_cast<DISPLAYCONFIG_DEVICE_INFO_TYPE>(
			DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO_2);
		getColorInfo2.header.size = sizeof(getColorInfo2);
		getColorInfo2.header.adapterId = identifier.adapterId;
		getColorInfo2.header.id = identifier.id;

		if (ERROR_SUCCESS == DisplayConfigGetDeviceInfo(&getColorInfo2.header))
		{
			if (getColorInfo2.activeColorMode == DISPLAYCONFIG_ADVANCED_COLOR_MODE_HDR)
				hdrEnabled = true;

			if (getColorInfo2.highDynamicRangeSupported == TRUE)
				hdrSupported = true;
		}
	}
	else // older than Windows 11 24H2
	{
		DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO getColorInfo = {};
		getColorInfo.header.type = DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO;
		getColorInfo.header.size = sizeof(getColorInfo);
		getColorInfo.header.adapterId = identifier.adapterId;
		getColorInfo.header.id = identifier.id;

		if (ERROR_SUCCESS == DisplayConfigGetDeviceInfo(&getColorInfo.header))
		{
			if (getColorInfo.advancedColorSupported && !getColorInfo.wideColorEnforced)
				hdrSupported = true;

			if (hdrSupported && getColorInfo.advancedColorEnabled)
				hdrEnabled = true;
		}
	}
	return hdrEnabled;
}

static bool GetHDRStatus(UINT32 uid)
{
	DISPLAYCONFIG_MODE_INFO identifier = {};
	if (!TryGetDisplayTargetIdentifier(uid, identifier))
		return false;
	return GetHDRStatusForTarget(identifier);
}

static void SetGlobalHDR(bool enabled)
{
	std::vector<DISPLAYCONFIG_PATH_INFO> paths;
	std::vector<DISPLAYCONFIG_MODE_INFO> modes;
	if (!QueryActiveDisplayConfig(paths, modes))
		return;

	for (const auto& mode : modes)
	{
		if (mode.infoType == DISPLAYCONFIG_MODE_INFO_TYPE_TARGET)
			SetHDRForTarget(mode, enabled);
	}
}

static UINT32 _GetColorDepth(UINT32 uid)
{
	DISPLAYCONFIG_MODE_INFO identifier = {};
	if (!TryGetDisplayTargetIdentifier(uid, identifier))
		return 0;

	DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO getColorInfo = {};
	getColorInfo.header.type = DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO;
	getColorInfo.header.size = sizeof(getColorInfo);
	getColorInfo.header.adapterId = identifier.adapterId;
	getColorInfo.header.id = identifier.id;

	if (ERROR_SUCCESS == DisplayConfigGetDeviceInfo(&getColorInfo.header))
		return getColorInfo.bitsPerColorChannel;

	return 0;
}

static void _SetColorDepth(UINT32 /*uid*/, UINT32 /*colorDepth*/)
{
	// Windows CCD DisplayConfig API does not expose a public setter for bitsPerColorChannel;
	// color depth switching is handled via NvAPI on NVIDIA GPUs in managed code.
	// Previous implementation erroneously sent DISPLAYCONFIG_DEVICE_INFO_SET_ADVANCED_COLOR_STATE
	// (enabling HDR instead of changing color depth) and wrote past header.size.
}

static bool GetHDRStatus()
{
	std::vector<DISPLAYCONFIG_PATH_INFO> paths;
	std::vector<DISPLAYCONFIG_MODE_INFO> modes;
	if (!QueryActiveDisplayConfig(paths, modes))
		return false;

	for (const auto& mode : modes)
	{
		if (mode.infoType == DISPLAYCONFIG_MODE_INFO_TYPE_TARGET && GetHDRStatusForTarget(mode))
			return true;
	}
	return false;
}

extern "C"
{
	__declspec(dllexport) void SetGlobalHDRState(bool enabled)
	{
		SetGlobalHDR(enabled);
	}

	__declspec(dllexport) bool GetGlobalHDRState()
	{
		return GetHDRStatus();
	}

	__declspec(dllexport) void SetHDRState(UINT32 uid, bool enabled)
	{
		SetHDR(uid, enabled);
	}

	__declspec(dllexport) bool GetHDRState(UINT32 uid)
	{
		return GetHDRStatus(uid);
	}

	__declspec(dllexport) UINT32 GetUID(UINT32 id)
	{
		return _GetUID(id);
	}

	__declspec(dllexport) UINT32 GetColorDepth(UINT32 uid)
	{
		return _GetColorDepth(uid);
	}

	__declspec(dllexport) void SetColorDepth(UINT32 uid, UINT32 colorDepth)
	{
		_SetColorDepth(uid, colorDepth);
	}
}
