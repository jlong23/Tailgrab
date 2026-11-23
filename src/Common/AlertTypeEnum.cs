using System.Windows.Media;
using Tailgrab.PlayerManagement;
using WpfBrush = System.Windows.Media.Brush;
using WpfBrushes = System.Windows.Media.Brushes;

namespace Tailgrab.Common
{
    public enum AlertTypeEnum
    {
        None = 0,
        Watch = 1,
        Nuisance = 2,
        Crasher = 3,
        Staff = 4
    }

    public class AlertTypeEnumMapper
    {
        public static string MapEnumToDescription(AlertTypeEnum alertTypeEnum)
        {
            var resources = System.Windows.Application.Current.Resources;
            string key = alertTypeEnum switch
            {
                AlertTypeEnum.None => "Text.AlertTypeEnum.None",
                AlertTypeEnum.Watch => "Text.AlertTypeEnum.Watch",
                AlertTypeEnum.Nuisance => "Text.AlertTypeEnum.Nuisance",
                AlertTypeEnum.Crasher => "Text.AlertTypeEnum.Crasher",
                AlertTypeEnum.Staff => "Text.AlertTypeEnum.Staff",
                _ => "Text.AlertTypeEnum.Default",
            };
            return (string)resources[key];
        }

        public static AlertTypeEnum MapStringToEnum(string alertType)
        {
            return alertType switch
            {
                "Watch" => AlertTypeEnum.Watch,
                "Nuisance" => AlertTypeEnum.Nuisance,
                "Crasher" => AlertTypeEnum.Crasher,
                "Staff" => AlertTypeEnum.Staff,
                _ => AlertTypeEnum.None
            };
        }

        public static string MapEnumToString(AlertTypeEnum alertType)
        {
            return alertType switch
            {
                AlertTypeEnum.Watch => "Watch",
                AlertTypeEnum.Nuisance => "Nuisance",
                AlertTypeEnum.Crasher => "Crasher",
                AlertTypeEnum.Staff => "Staff",
                _ => "None"
            };
        }

        public static AlertDisplayItem MapEnumToAlertDisplayItem(AlertTypeEnum alertType)
        {
            return new AlertDisplayItem
            {
                IconGeometry = MapEnumToIcon(alertType),
                IconBrush = MapEnumToIconBrush(alertType),
                IconClass = "User Trust",
                Description = MapEnumToDescription(alertType),
                AlertColor = MapEnumToIconBrush(alertType).ToString()
            };
        }


        public static Geometry MapEnumToIcon(AlertTypeEnum alertType)
        {
            var resources = System.Windows.Application.Current.Resources;
            string key = alertType switch
            {
                AlertTypeEnum.None => "Icon.AlertTypeEnum.None",
                AlertTypeEnum.Watch => "Icon.AlertTypeEnum.Watch",
                AlertTypeEnum.Nuisance => "Icon.AlertTypeEnum.Nuisance",
                AlertTypeEnum.Crasher => "Icon.AlertTypeEnum.Crasher",
                AlertTypeEnum.Staff => "Icon.AlertTypeEnum.Staff",
                _ => "Icon.AlertTypeEnum.Default",
            };
            if (key == "Icon.AlertTypeEnum.Default")
            {
                return Geometry.Empty;
            }


            return (Geometry)resources[key];
        }

        public static WpfBrush MapEnumToIconBrush(AlertTypeEnum alertType)
        {
            var resources = System.Windows.Application.Current.Resources;
            string key = alertType switch
            {
                AlertTypeEnum.None => "Brush.AlertTypeEnum.None",
                AlertTypeEnum.Watch => "Brush.AlertTypeEnum.Watch",
                AlertTypeEnum.Nuisance => "Brush.AlertTypeEnum.Nuisance",
                AlertTypeEnum.Crasher => "Brush.AlertTypeEnum.Crasher",
                AlertTypeEnum.Staff => "Brush.AlertTypeEnum.Staff",
                _ => "Brush.AlertTypeEnum.Default",
            };
            return (WpfBrush)resources[key];
        }

        public static List<AlertTypeOption> AlertTypeOptions()
        {
            return new List<AlertTypeOption> {
                new AlertTypeOption("None", AlertTypeEnum.None),
                new AlertTypeOption("Watch", AlertTypeEnum.Watch),
                new AlertTypeOption("Nuisance", AlertTypeEnum.Nuisance),
                new AlertTypeOption("Crasher", AlertTypeEnum.Crasher),
                new AlertTypeOption("Staff", AlertTypeEnum.Staff)
            };
        }
    }
}
