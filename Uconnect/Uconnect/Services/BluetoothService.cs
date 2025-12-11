using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Networking.Sockets;
using Windows.Storage.Streams;

namespace Uconnect.Services
{
    public partial class BluetoothService : IDisposable
    {
        private StreamSocket _socket;
        private DataWriter _writer;
        private bool _isConnected = false;

        public event Action<string> LogReceived;
        public event Action<byte[]> PacketReceived;
        public event Action ConnectionLost;

        public bool IsConnected => _isConnected;

        public async Task ConnectAsync(string deviceId)
        {
            try
            {
                var btDevice = await BluetoothDevice.FromIdAsync(deviceId);
                var services = await btDevice.GetRfcommServicesForIdAsync(RfcommServiceId.FromUuid(BtConstants.SPP_UUID));

                if (services.Services.Count > 0)
                {
                    _socket = new StreamSocket();
                    await _socket.ConnectAsync(services.Services[0].ConnectionHostName, services.Services[0].ConnectionServiceName);
                    _writer = new DataWriter(_socket.OutputStream);
                    _isConnected = true;

                    _ = ListenForData();
                }
                else
                {
                    throw new Exception("SPP сервис недоступен на устройстве.");
                }
            }
            catch (Exception ex)
            {
                Dispose();
                throw ex;
            }
        }

        public async Task SendCommandAsync(byte[] payload)
        {
            if (!_isConnected || _writer == null) return;

            try
            {
                ushort crc = CalculateCrc16(payload);
                byte[] crcBytes = BitConverter.GetBytes(crc);
                if (!BitConverter.IsLittleEndian) Array.Reverse(crcBytes);

                byte[] fullPacket = new byte[BtConstants.HEADER_TX.Length + payload.Length + 2];
                Array.Copy(BtConstants.HEADER_TX, 0, fullPacket, 0, BtConstants.HEADER_TX.Length);
                Array.Copy(payload, 0, fullPacket, BtConstants.HEADER_TX.Length, payload.Length);
                fullPacket[fullPacket.Length - 2] = crcBytes[0];
                fullPacket[fullPacket.Length - 1] = crcBytes[1];

                LogReceived?.Invoke($"[TX] {BitConverter.ToString(fullPacket).Replace("-", " ")}");

                _writer.WriteBytes(fullPacket);
                await _writer.StoreAsync();
            }
            catch
            {
                ConnectionLost?.Invoke();
            }
        }

        public async Task SendRawAsync(byte[] bytes)
        {
            if (!_isConnected || _writer == null) return;
            LogReceived?.Invoke($"[TX-RAW] {BitConverter.ToString(bytes).Replace("-", " ")}");
            _writer.WriteBytes(bytes);
            await _writer.StoreAsync();
        }

        private async Task ListenForData()
        {
            try
            {
                var reader = new DataReader(_socket.InputStream) { InputStreamOptions = InputStreamOptions.Partial };
                while (_isConnected)
                {
                    uint bytesRead = await reader.LoadAsync(1024);
                    if (bytesRead > 0)
                    {
                        byte[] chunk = new byte[bytesRead];
                        reader.ReadBytes(chunk);
                        ProcessBuffer(new List<byte>(chunk));
                    }
                }
            }
            catch
            {
                if (_isConnected) ConnectionLost?.Invoke();
            }
        }

        private void ProcessBuffer(List<byte> buffer)
        {
            byte[] arr = buffer.ToArray();
            for (int i = 0; i <= arr.Length - 5; i++)
            {
                bool isHeader = (arr[i] == BtConstants.HEADER_RX[0] &&
                                 arr[i + 1] == BtConstants.HEADER_RX[1] &&
                                 arr[i + 2] == BtConstants.HEADER_RX[2]);

                if (isHeader)
                {
                    byte byteAtIndex3 = arr[i + 3];
                    int packetSize = 0;

                    if (byteAtIndex3 == 0x11) packetSize = 9;
                    else packetSize = 3 + 1 + byteAtIndex3 + 2;

                    if (i + packetSize <= arr.Length)
                    {
                        byte[] packet = new byte[packetSize];
                        Array.Copy(arr, i, packet, 0, packetSize);

                        LogReceived?.Invoke($"[RX] {BitConverter.ToString(packet).Replace("-", " ")}");
                        PacketReceived?.Invoke(packet);

                        i += packetSize - 1;
                    }
                }
            }
        }

        private ushort CalculateCrc16(byte[] data)
        {
            ushort crc = 0xFFFF;
            for (int i = 0; i < data.Length; i++)
            {
                crc ^= data[i];
                for (int j = 0; j < 8; j++)
                {
                    if ((crc & 0x0001) != 0) { crc >>= 1; crc ^= 0xA001; }
                    else { crc >>= 1; }
                }
            }
            return crc;
        }

        public void Dispose()
        {
            _isConnected = false;
            try { _writer?.DetachStream(); _writer?.Dispose(); } catch { }
            try { _socket?.Dispose(); } catch { }
            _writer = null; _socket = null;
        }
    }
}