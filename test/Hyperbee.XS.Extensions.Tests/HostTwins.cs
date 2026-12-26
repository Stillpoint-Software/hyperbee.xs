namespace Hyperbee.XS.Extensions.Tests.Hidden
{
    public static class HostOuter
    {
        public class HostNestedTwin { public int Number => 1; }
    }

    internal class HostTwin { public int Number => 1; }
}

namespace Hyperbee.XS.Extensions.Tests.Shown
{
    public class HostTwin { public int Number => 2; }
    public class HostNestedTwin { public int Number => 2; }
}
