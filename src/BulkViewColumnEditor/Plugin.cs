using System.ComponentModel.Composition;
using XrmToolBox.Extensibility;
using XrmToolBox.Extensibility.Interfaces;

namespace BulkViewColumnEditor
{
    [Export(typeof(IXrmToolBoxPlugin))]
    [ExportMetadata("Name", "Bulk View Column Editor")]
    [ExportMetadata("Description", "Build ordered column templates and apply them across multiple Dynamics 365 views with backup and conflict checks.")]
    [ExportMetadata("BackgroundColor", "#123C52")]
    [ExportMetadata("PrimaryFontColor", "#FFFFFF")]
    [ExportMetadata("SecondaryFontColor", "#C8E9E4")]
    [ExportMetadata("SmallImageBase64", "iVBORw0KGgoAAAANSUhEUgAAACAAAAAgCAYAAABzenr0AAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAC6SURBVFhHYxCyCfo/kJgBXYDeeNQBow7A6gDf3Nr/nfNWUh2DzEW3C6sDQIppAUDmots1OB0w4FFAT4zVAdhCAOZ6fHLKybn/TTo7cGKQPLpdWB0AMhQdgMQIyYEsCbu2DycGyaPbNeqA4esA38MbwHzPnSvp7wCQ5ZaT+sFiRi2tYD5dHYBuES5xmjnAdf3i/zpl1WAx9ZwSMJ+uDhjwNIALjzpg1AFEOwBflYtPjmrVMT3xqANGHQAAoRMIn1xD/QoAAAAASUVORK5CYII=")]
    [ExportMetadata("BigImageBase64", "iVBORw0KGgoAAAANSUhEUgAAAFAAAABQCAYAAACOEfKtAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAG/SURBVHhe7dgxSh1RAIVh15AdCOnTWLoFm1fYprATdAcB7eIm7O3S2dlY27od5QqD8X8+D3OP1eO/8DXjzIH7gwRz8ON486J5B3ygdQxYMmDJgCUDlgxYMmDJgCUDlgxYMmDJgCUDlgxYmgp4c3u3t3jXZCrgPh/eNTEgDu+aGBCHd00MiMO7JgbE4V0TA+LwrokBcXjXZCqg3hmwZMCSAUsGLE0FXHs++yN9PFt7uDGcPj98K+4nBgTuJwYE7icGBO4nBgTuJwYE7icGBO4nBgTuJwYE7icGBO4nBgTuJwYE7id7HXDzdP9ydPP3g/GM7xlwh5PHf1vvj2d8z4A7GBCHGwMDDMuv66+r6633x7Pl5/zOgCsj8Ls13y4MOPntwoCT3y72MuDPs8s3h7/Pt94fz5af8zsDgv8K43BjYAADfnG4MTDA//xLBIcbAwO0uJ8YELifGBC4nxgQuJ8YELifGBC4nxgQuJ8YELifGBC4nxgQuJ8YELifGBC4nxgQuJ8YELifTAUcl1/j5OLP1sZ4xvcSbgz876oW95OpgHpnwJIBSwYsGbBkwJIBSwYsGbBkwJIBSwYsGbBkwNIrtqpyKEwXVdEAAAAASUVORK5CYII=")]
    public sealed class Plugin : PluginBase
    {
        public override IXrmToolBoxPluginControl GetControl()
        {
            return new EditorControl();
        }
    }
}
