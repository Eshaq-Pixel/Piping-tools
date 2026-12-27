using System;
using System.IO;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using PipingIso.Core;

namespace PipingIso.Revit
{
    /// تنظیمات داخل خود فایل .rvt ذخیره می‌شود (ExtensibleStorage روی Project Information)
    public static class SettingsStore
    {
        static readonly Guid SchemaGuid = new Guid("3f5a6c1e-2b7d-4d0a-9e61-7a1b2c3d4e5f");

        public static string DefaultProfilePath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PipingIso", "default-profile.json");

        static Schema MakeSchema()
        {
            var sb = new SchemaBuilder(SchemaGuid);
            sb.SetSchemaName("PipingIsoSettings");
            sb.SetVendorId("PISO");
            sb.SetReadAccessLevel(AccessLevel.Public);
            sb.SetWriteAccessLevel(AccessLevel.Public);
            sb.AddSimpleField("Json", typeof(string));
            return sb.Finish();
        }

        public static ProjectSettings Load(Document doc)
        {
            try
            {
                var schema = Schema.Lookup(SchemaGuid);
                if (schema != null)
                {
                    Entity ent = doc.ProjectInformation.GetEntity(schema);
                    if (ent != null && ent.IsValid())
                    {
                        string json = ent.Get<string>("Json");
                        if (!string.IsNullOrWhiteSpace(json)) return ProjectSettings.FromJson(json);
                    }
                }
            }
            catch { }

            // پروژهٔ جدید: از Profile پیش‌فرض کاربر شروع می‌کنیم (اگر قبلاً ذخیره کرده باشد)
            try
            {
                if (File.Exists(DefaultProfilePath)) return ProjectSettings.FromJson(File.ReadAllText(DefaultProfilePath));
            }
            catch { }
            return new ProjectSettings();
        }

        public static void Save(Document doc, ProjectSettings st)
        {
            using (var t = new Transaction(doc, "PipingIso: save settings"))
            {
                t.Start();
                Schema schema = Schema.Lookup(SchemaGuid) ?? MakeSchema();
                var ent = new Entity(schema);
                ent.Set<string>("Json", st.ToJson());
                doc.ProjectInformation.SetEntity(ent);
                t.Commit();
            }
            try   // نگاشت Familyها برای پروژه‌های بعدی هم نگه داشته می‌شود
            {
                Directory.CreateDirectory(Path.GetDirectoryName(DefaultProfilePath));
                File.WriteAllText(DefaultProfilePath, st.ExportProfile());
            }
            catch { }
        }
    }
}
