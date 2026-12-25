using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;

using Windows.Management.Deployment;
using Windows.ApplicationModel;

namespace AutoActions.UWP
{
    public static class UWPAppsManager
    {
        static PackageManager manager = new PackageManager();


        private const string xboxPassAppFN = "Microsoft.GamingApp_8wekyb3d8bbwe";


        private static string GetCurrentUserSid()
        {
            using (var identity = WindowsIdentity.GetCurrent())
                return identity.User?.Value;
        }

        public static UWPApp GetUWPApp(string packageNameOrFamilyPackageName, string identity = "")
        {
            string userSid = GetCurrentUserSid();
            var package = manager.FindPackageForUser(userSid, packageNameOrFamilyPackageName);
            if (package == null)
                return GetUWPAppCompatible(packageNameOrFamilyPackageName, identity);
            return new UWPApp(package);
        }

        private static UWPApp GetUWPAppCompatible(string familyPackageName, string identity)
        {
            string userSid = GetCurrentUserSid();
            foreach (var package in manager.FindPackagesForUser(userSid))
            {
                try
                {
                    UWPApp uwpApp = new UWPApp(package);
                    if (uwpApp.FamilyPackageName.Equals(familyPackageName) && (string.IsNullOrEmpty(identity) || uwpApp.Identity.Equals(identity)))
                        return uwpApp;
                }
                catch {}
            }
            return null;
        }


        public static List<ApplicationItem> GetUWPApps()
        {

            Globals.Logs.Add($"Retrieving UWP apps...", false);

            List<ApplicationItem> uwpApps = new List<ApplicationItem>();
            IEnumerable<Package> packages = manager.FindPackagesForUser(GetCurrentUserSid());
            try
            {
                foreach (var package in packages)
                {
                    string s = package.DisplayName;
                    if (package.IsFramework || package.IsResourcePackage || package.SignatureKind != PackageSignatureKind.Store )
                    {
                        continue;
                    }

                    try
                    {
                        if (package.InstalledLocation == null)
                        {
                            continue;
                        }
                    }
                    catch
                    {
                        continue;
                    }

                    try
                    {
                        UWPApp uwpApp = new UWPApp(package);
                        if (!string.IsNullOrEmpty(uwpApp.ApplicationID))
                         uwpApps.Add(new ApplicationItem(uwpApp));
                    }
                    catch
                    {
                        continue;
                    }
                }
                return uwpApps.OrderBy(u => u.DisplayName).ToList();
            }
            catch (Exception ex)
            {
                Globals.Logs.AddException($"Retrieving UWP apps failed.", ex);
                throw;
            }
        }

        public static void StartUWPApp(string FamilyPackage, string applicationID)
        {
            using (Process process = new Process())
            {
                process.StartInfo.FileName = "explorer.exe";
                process.StartInfo.UseShellExecute = false;
                process.StartInfo.ArgumentList.Add($"shell:AppsFolder\\{FamilyPackage}!{applicationID}");
                process.Start();
            }
        }

    }
}
