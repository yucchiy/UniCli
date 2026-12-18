using System;

namespace UniCli.Protocol
{
    [Serializable]
    public class CommandRequest
    {
        public string command;
        public string data;
        public string format; // "json" or "text"; empty/null treated as "json"
        public string cwd; // client's working directory for resolving relative paths
        public string clientVersion; // client application version for compatibility check
        public string requestId; // unique per invocation and kept across retries, so a resent request can be matched to work that outlived a domain reload
    }
}
