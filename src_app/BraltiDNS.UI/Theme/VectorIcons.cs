using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows.Media;

namespace BraltiDNS.UI.Theme
{
    public enum VectorIconKind
    {
        ShieldCheck = 0,
        ShieldOff = 1,
        ShieldAlert = 2,
        SyncHourglass = 3,
        SettingsGear = 4,
        ChevronBack = 5,
        ChevronDown = 6,
        ChevronUp = 7,
        ExternalLink = 8,
        Copy = 9,
        Trash = 10,
        ServiceBolt = 11,
        Power = 12,
        Sliders = 13
    }

    public sealed class VectorIconSpec
    {
        public VectorIconSpec(VectorIconKind kind, string pathData, bool isDirectional)
        {
            Kind = kind;
            PathData = pathData;
            IsDirectional = isDirectional;
            Geometry parsed = Geometry.Parse(pathData);
            if (parsed.CanFreeze)
            {
                parsed.Freeze();
            }

            Geometry = parsed;
        }

        public VectorIconKind Kind { get; private set; }
        public string PathData { get; private set; }
        public Geometry Geometry { get; private set; }
        public bool IsDirectional { get; private set; }
    }

    public static class VectorIcons
    {
        private static readonly Dictionary<VectorIconKind, VectorIconSpec> Specs = BuildSpecs();
        private static readonly ReadOnlyCollection<VectorIconKind> Kinds =
            new ReadOnlyCollection<VectorIconKind>(new List<VectorIconKind>(Specs.Keys));

        public static IList<VectorIconKind> AllKinds
        {
            get { return Kinds; }
        }

        public static VectorIconSpec Get(VectorIconKind kind)
        {
            VectorIconSpec spec;
            if (Specs.TryGetValue(kind, out spec))
            {
                return spec;
            }

            throw new ArgumentOutOfRangeException("kind");
        }

        private static Dictionary<VectorIconKind, VectorIconSpec> BuildSpecs()
        {
            Dictionary<VectorIconKind, VectorIconSpec> map = new Dictionary<VectorIconKind, VectorIconSpec>();

            // All geometries normalized strictly to a 24x24 DIP coordinate viewbox (1.75 DIP stroke).
            // Universal icons explicitly set IsDirectional = false so they do NOT mirror in Arabic RTL.
            // Directional icons (ChevronBack, ExternalLink) set IsDirectional = true so WPF mirrors them automatically.

            map[VectorIconKind.ShieldCheck] = new VectorIconSpec(
                VectorIconKind.ShieldCheck,
                "M 12,2.5 L 4.5,5.5 V 11.2 C 4.5,16.1 7.7,20.3 12,21.5 C 16.3,20.3 19.5,16.1 19.5,11.2 V 5.5 Z M 8.8,12.2 L 11.0,14.4 L 15.5,9.8",
                false);

            map[VectorIconKind.ShieldOff] = new VectorIconSpec(
                VectorIconKind.ShieldOff,
                "M 12,2.5 L 4.5,5.5 V 11.2 C 4.5,16.1 7.7,20.3 12,21.5 C 16.3,20.3 19.5,16.1 19.5,11.2 V 5.5 Z M 8.5,12 H 15.5",
                false);

            map[VectorIconKind.ShieldAlert] = new VectorIconSpec(
                VectorIconKind.ShieldAlert,
                "M 12,2.5 L 4.5,5.5 V 11.2 C 4.5,16.1 7.7,20.3 12,21.5 C 16.3,20.3 19.5,16.1 19.5,11.2 V 5.5 Z M 12,8 V 12.8 M 12,16 V 16.4",
                false);

            map[VectorIconKind.SyncHourglass] = new VectorIconSpec(
                VectorIconKind.SyncHourglass,
                "M 6.5,3.5 H 17.5 M 6.5,20.5 H 17.5 M 8,3.5 V 6.5 C 8,8.7 10,10.5 12,12 C 10,13.5 8,15.3 8,17.5 V 20.5 M 16,3.5 V 6.5 C 16,8.7 14,10.5 12,12 C 14,13.5 16,15.3 16,17.5 V 20.5",
                false);

            map[VectorIconKind.SettingsGear] = new VectorIconSpec(
                VectorIconKind.SettingsGear,
                "M 12,15.2 A 3.2,3.2 0 1 1 12,8.8 A 3.2,3.2 0 1 1 12,15.2 Z M 19.4,15 A 1.65,1.65 0 0 0 19.73,16.82 L 19.79,16.88 A 2,2 0 1 1 16.96,19.71 L 16.9,19.65 A 1.65,1.65 0 0 0 15.08,19.32 A 1.65,1.65 0 0 0 14.08,20.83 V 21 A 2,2 0 1 1 10.08,21 V 20.91 A 1.65,1.65 0 0 0 9,19.4 A 1.65,1.65 0 0 0 7.18,19.73 L 7.12,19.79 A 2,2 0 1 1 4.29,16.96 L 4.35,16.9 A 1.65,1.65 0 0 0 4.68,15.08 A 1.65,1.65 0 0 0 3.17,14.08 H 3 A 2,2 0 1 1 3,10.08 H 3.09 A 1.65,1.65 0 0 0 4.6,9 A 1.65,1.65 0 0 0 4.27,7.18 L 4.21,7.12 A 2,2 0 1 1 7.04,4.29 L 7.1,4.35 A 1.65,1.65 0 0 0 8.92,4.68 H 9 A 1.65,1.65 0 0 0 10,3.17 V 3 A 2,2 0 1 1 14,3 V 3.09 A 1.65,1.65 0 0 0 15,4.6 A 1.65,1.65 0 0 0 16.82,4.27 L 16.88,4.21 A 2,2 0 1 1 19.71,7.04 L 19.65,7.1 A 1.65,1.65 0 0 0 19.32,8.92 V 9 A 1.65,1.65 0 0 0 20.83,10 H 21 A 2,2 0 1 1 21,14 H 20.91 A 1.65,1.65 0 0 0 19.4,15 Z",
                false);

            map[VectorIconKind.ChevronBack] = new VectorIconSpec(
                VectorIconKind.ChevronBack,
                "M 15.5,5.5 L 9,12 L 15.5,18.5",
                true);

            map[VectorIconKind.ChevronDown] = new VectorIconSpec(
                VectorIconKind.ChevronDown,
                "M 6,9 L 12,15 L 18,9",
                false);

            map[VectorIconKind.ChevronUp] = new VectorIconSpec(
                VectorIconKind.ChevronUp,
                "M 6,15 L 12,9 L 18,15",
                false);

            map[VectorIconKind.ExternalLink] = new VectorIconSpec(
                VectorIconKind.ExternalLink,
                "M 14,4 H 20 V 10 M 10,14 L 20,4 M 18,13.5 V 18.5 C 18,19.3 17.3,20 16.5,20 H 5.5 C 4.7,20 4,19.3 4,18.5 V 7.5 C 4,6.7 4.7,6 5.5,6 H 10.5",
                true);

            map[VectorIconKind.Copy] = new VectorIconSpec(
                VectorIconKind.Copy,
                "M 9,9 H 18.5 C 19.3,9 20,9.7 20,10.5 V 18.5 C 20,19.3 19.3,20 18.5,20 H 10.5 C 9.7,20 9,19.3 9,18.5 Z M 6,15 H 5.5 C 4.7,15 4,14.3 4,13.5 V 5.5 C 4,4.7 4.7,4 5.5,4 H 13.5 C 14.3,4 15,4.7 15,5.5 V 6",
                false);

            map[VectorIconKind.Trash] = new VectorIconSpec(
                VectorIconKind.Trash,
                "M 4.5,6.5 H 19.5 M 9.5,6.5 V 4.8 C 9.5,4.3 9.9,4 10.4,4 H 13.6 C 14.1,4 14.5,4.3 14.5,4.8 V 6.5 M 6.5,6.5 L 7.4,19 C 7.5,19.6 8,20 8.6,20 H 15.4 C 16,20 16.5,19.6 16.6,19 L 17.5,6.5 M 10,10.5 V 16.5 M 14,10.5 V 16.5",
                false);

            map[VectorIconKind.ServiceBolt] = new VectorIconSpec(
                VectorIconKind.ServiceBolt,
                "M 13.2,2.5 L 5.5,13.2 H 11.8 L 10.8,21.5 L 18.5,10.8 H 12.2 Z",
                false);

            map[VectorIconKind.Power] = new VectorIconSpec(
                VectorIconKind.Power,
                "M 12,3.5 V 11.5 M 7.2,6.4 A 7.5,7.5 0 1 0 16.8,6.4",
                false);

            map[VectorIconKind.Sliders] = new VectorIconSpec(
                VectorIconKind.Sliders,
                "M 4,7 H 10 M 14,7 H 20 M 12,7 A 2,2 0 1 1 12,7.01 M 4,12 H 14 M 18,12 H 20 M 16,12 A 2,2 0 1 1 16,12.01 M 4,17 H 7 M 11,17 H 20 M 9,17 A 2,2 0 1 1 9,17.01",
                false);

            return map;
        }
    }
}
