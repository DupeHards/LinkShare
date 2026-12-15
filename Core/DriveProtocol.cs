using System.Buffers.Binary;
using System.Net.Security;
using System.Net.Sockets;
using System.Text.Json;

namespace LinkShare.Core;

public sealed partial class PeerNetwork
{
    public Func<Peer,DriveRequest,CancellationToken,Task<DriveResult>>? DriveApproval { get; set; }
    readonly SemaphoreSlim driveGate = new(1);

    static async Task WriteDrive<T>(Stream stream,T value,CancellationToken token)
    {
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(value);
        if (data.Length > 4096) throw new InvalidDataException();
        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(header,data.Length);
        await stream.WriteAsync(header,token);
        await stream.WriteAsync(data,token);
    }

    static async Task<T> ReadDrive<T>(Stream stream,CancellationToken token)
    {
        byte[] header = new byte[4];
        await stream.ReadExactlyAsync(header,token);
        int size = BinaryPrimitives.ReadInt32BigEndian(header);
        if (size is < 1 or > 4096) throw new InvalidDataException();
        byte[] data = new byte[size];
        await stream.ReadExactlyAsync(data,token);
        return JsonSerializer.Deserialize<T>(data) ?? throw new InvalidDataException();
    }

    async Task ReceiveDrive(SslStream tls,CancellationTokenSource limit)
    {
        try
        {
            var request = await ReadDrive<DriveRequest>(tls,limit.Token);
            DriveMapping.Validate(request);
            if (!peers.TryGetValue(Id(tls.RemoteCertificate!),out var peer)) return;
            if (DriveApproval == null || !driveGate.Wait(0))
            {
                await WriteDrive(tls,new DriveResult(DriveStatus.Busy),limit.Token);
                return;
            }
            try
            {
                limit.CancelAfter(TimeSpan.FromMinutes(4));
                var result = await DriveApproval(peer,request,limit.Token).WaitAsync(limit.Token);
                if (Valid(tls.RemoteCertificate,peer.Code))
                    await WriteDrive(tls,result,limit.Token);
            }
            finally { driveGate.Release(); }
        }
        catch (Exception e) { Console.Error.WriteLine(e.Message); }
    }

    public async Task<DriveResult> Deploy(Peer peer,DriveRequest request,int port=Port)
    {
        DriveMapping.Validate(request);
        if (!peers.TryGetValue(peer.Code,out var saved) || saved != peer) return new(DriveStatus.Canceled);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        limit.CancelAfter(12000);
        using var client = new TcpClient();
        bool submitted = false;
        try
        {
            await client.ConnectAsync(peer.Address,port,limit.Token);
            using var tls = new SslStream(client.GetStream(),false,(_,c,_,_)=>Valid(c,peer.Code),
                (_,_,_,_,_)=>certificate);
            await tls.AuthenticateAsClientAsync(ClientOptions(peer),limit.Token);
            if (!Valid(tls.RemoteCertificate,peer.Code)) return new(DriveStatus.Canceled);
            await tls.WriteAsync("LS6-MAP!"u8.ToArray(),limit.Token);
            submitted = true;
            await WriteDrive(tls,request,limit.Token);
            limit.CancelAfter(TimeSpan.FromMinutes(5));
            var answer = await ReadDrive<DriveResult>(tls,limit.Token);
            if (answer.Letter == null || answer.Letter.Length > 1 ||
                (answer.Letter.Length == 1 && answer.Letter[0] is < 'D' or > 'Z') ||
                !Enum.IsDefined(answer.Status) || answer.Status is DriveStatus.Pending or DriveStatus.Sending)
                return new(DriveStatus.Unknown);
            return answer;
        }
        catch (Exception e) when (e is IOException or SocketException or OperationCanceledException)
        { return new(submitted ? DriveStatus.Unknown : DriveStatus.Pending); }
    }
}
