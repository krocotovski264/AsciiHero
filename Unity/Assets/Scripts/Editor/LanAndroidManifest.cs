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
            foreach (string permission in new[] { "CHANGE_WIFI_MULTICAST_STATE", "ACCESS_LOCAL_NETWORK" })
            {
                string name="android.permission."+permission;
                if (!document.Root.Elements("uses-permission").Any(e=>(string)e.Attribute(android+"name")==name))
                    document.Root.AddFirst(new XElement("uses-permission",new XAttribute(android+"name",name)));
            }
            document.Save(file);
        }
    }
}
#endif
