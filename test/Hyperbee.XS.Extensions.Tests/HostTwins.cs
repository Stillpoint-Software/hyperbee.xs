namespace Hyperbee.XS.Extensions.Tests.Hidden
{
    internal class HostTwin { public int Number => 1; }
}

namespace Hyperbee.XS.Extensions.Tests.Shown
{
    public class HostTwin { public int Number => 2; }
    public class HostNestedTwin { public int Number => 2; }
}
