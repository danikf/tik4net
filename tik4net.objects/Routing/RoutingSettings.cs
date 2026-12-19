namespace tik4net.Objects.Routing
{
    /// <summary>
    /// /routing/settings — the routing processes' global settings (singleton, RouterOS 7).
    /// https://help.mikrotik.com/docs/display/ROS/Routing
    /// </summary>
    [TikEntity("/routing/settings", IsSingleton = true, MinRouterOs = "7")]
    public class RoutingSettings
    {
        /// <summary>check-gateway-ping-count — how many pings a route's <c>check-gateway=ping</c> sends before the gateway counts as unreachable.</summary>
        [TikProperty("check-gateway-ping-count", WinboxLabel = "Check Gateway Ping Count")]
        public TikField<int?> CheckGatewayPingCount { get; set; }

        /// <summary>check-gateway-ping-interval — the interval of the gateway pings.</summary>
        [TikProperty("check-gateway-ping-interval", WinboxLabel = "Check Gateway Ping Interval")]
        public TikField<TikDuration?> CheckGatewayPingInterval { get; set; }

        /// <summary>check-gateway-ping-timeout — how long a gateway ping waits for its reply.</summary>
        [TikProperty("check-gateway-ping-timeout", WinboxLabel = "Check Gateway Ping Timeout")]
        public TikField<TikDuration?> CheckGatewayPingTimeout { get; set; }

        /// <summary>connected-in-chain — the routing filter chain applied to connected routes.</summary>
        [TikProperty("connected-in-chain")]
        public TikField<string?> ConnectedInChain { get; set; }

        /// <summary>dynamic-in-chain — the routing filter chain applied to dynamic routes.</summary>
        [TikProperty("dynamic-in-chain")]
        public TikField<string?> DynamicInChain { get; set; }

        /// <summary>policy-rules — the order in which the routing policy rule groups are evaluated.</summary>
        [TikProperty("policy-rules", WinboxLabel = "Policy Rules", MinRouterOs = "7.22")]
        public TikField<TikValueList<string>?> PolicyRules { get; set; }

        /// <summary>single-process — whether all routing protocols run in one process (less memory, no parallelism).</summary>
        [TikProperty("single-process", WinboxLabel = "Single Process")]
        public TikField<bool?> SingleProcess { get; set; }
    }
}
