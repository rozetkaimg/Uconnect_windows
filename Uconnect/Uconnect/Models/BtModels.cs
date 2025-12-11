

namespace Uconnect.Models
{
    public class BtDeviceInfo
    {
        public string Name { get; set; }
        public string Id { get; set; }
        public string MacAddress { get; set; }
    }

    public class ButtonActionItem
    {
        public string Name { get; set; }
        public byte Code { get; set; }
    }
}