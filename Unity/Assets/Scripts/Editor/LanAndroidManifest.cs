#if UNITY_ANDROID
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor.Android;

namespace AsciiHero.Editor
{
    sealed class LanAndroidManifest : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 10;
        public void OnPostGenerateGradleAndroidProject(string path)
        {
            string file=Path.Combine(path,"src","main","AndroidManifest.xml");
            var document=XDocument.Load(file);
            XNamespace android="http://schemas.android.com/apk/res/android";
            foreach (string permission in new[] { "CHANGE_WIFI_MULTICAST_STATE", "ACCESS_LOCAL_NETWORK", "REQUEST_INSTALL_PACKAGES" })
            {
                string name="android.permission."+permission;
                if (!document.Root.Elements("uses-permission").Any(e=>(string)e.Attribute(android+"name")==name))
                    document.Root.AddFirst(new XElement("uses-permission",new XAttribute(android+"name",name)));
            }
            var app = document.Root.Element("application");
            if (app == null) { app = new XElement("application"); document.Root.Add(app); }
            const string provider = "com.asciihero.updates.LanUpdateProvider";
            if (!app.Elements("provider").Any(e => (string)e.Attribute(android+"name") == provider))
                app.Add(new XElement("provider",
                    new XAttribute(android+"name", provider),
                    new XAttribute(android+"authorities", "${applicationId}.lanupdate"),
                    new XAttribute(android+"exported", "false"),
                    new XAttribute(android+"grantUriPermissions", "true")));
            const string receiver = provider + "$RestartReceiver";
            if (!app.Elements("receiver").Any(e => (string)e.Attribute(android+"name") == receiver))
                app.Add(new XElement("receiver", new XAttribute(android+"name", receiver),
                    new XAttribute(android+"exported", "false"),
                    new XElement("intent-filter", new XElement("action",
                        new XAttribute(android+"name", "android.intent.action.MY_PACKAGE_REPLACED")))));
            document.Save(file);
        }
    }
}
#endif
