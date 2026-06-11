using System.Net.WebSockets;
using System.Text;
using my_dotnet_app.Models;
using my_dotnet_app.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<RoomService>();

var app = builder.Build();

app.UseWebSockets();

// #region Test

app.MapGet("/", () =>
{
    return "Server is running";
});

app.MapGet("/hello", () =>
{
    return "Hello World!";
});

app.MapGet("/json", () =>
{
    return Results.Json(new
    {
        message = "Hello JSON",
        time = DateTime.Now
    });
});

app.MapPost("/echo", async (HttpContext context) =>
{
    using var reader = new StreamReader(context.Request.Body);
    var body = await reader.ReadToEndAsync();

    return Results.Json(new
    {
        received = body
    });
});

// #region Rooms REST

app.MapGet("/rooms", (RoomService roomService) =>
{
    return roomService.Rooms;
});

app.MapPost("/rooms", (RoomService roomService, ChatRoom room) =>
{
    roomService.Rooms.Add(room);

    return Results.Json(room);
});

app.MapPut("/rooms/{roomId}", async (HttpContext ctx, RoomService rs, ChatRoom cr) =>
{
    var roomId = ctx.Request.RouteValues["roomId"]?.ToString();
    if (roomId == null)
    {
        return Results.NotFound(new { message = "Room id not found" });
    }
    Console.WriteLine($"route id: {roomId}");
    // Console.WriteLine($"RoomId: {cr.Id}"); // will always generate random id
    Console.WriteLine($"Room Title New: {cr.Title}");

    var room = rs.Rooms.Find(r => r.Id == roomId);
    if (room == null)
    {
        return Results.NotFound(new { message = "Room not found" });
    }

    room.Title = cr.Title;

    return Results.Json(room);
});

app.MapDelete("/rooms/{roomId}", async (HttpContext ctx, RoomService rs) =>
{
    var roomId = ctx.Request.RouteValues["roomId"]?.ToString();
    if (roomId == null)
    {
        return Results.NotFound(new { message = "Room id not found" });
    }

    var room = rs.Rooms.Find(r => r.Id == roomId);
    if (room == null)
    {
        return Results.NotFound(new { message = "Room not found" });
    }

    rs.Rooms.Remove(room);

    return Results.Json(room);
});

// #region Rooms WebSocket

// Free for all websocket
var sockets = new List<WebSocket>();

app.Map("/ws", async context =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = 400;
        return;
    }

    var socket = await context.WebSockets.AcceptWebSocketAsync();

    sockets.Add(socket);

    Console.WriteLine("Client connected");

    var buffer = new byte[1024 * 4];

    while (socket.State == WebSocketState.Open)
    {
        var result = await socket.ReceiveAsync(
            new ArraySegment<byte>(buffer),
            CancellationToken.None
        );

        if (result.MessageType == WebSocketMessageType.Close)
        {
            sockets.Remove(socket);

            await socket.CloseAsync(
                WebSocketCloseStatus.NormalClosure,
                "Closed by server",
                CancellationToken.None
            );

            Console.WriteLine("Client disconnected");

            break;
        }

        var message = Encoding.UTF8.GetString(buffer, 0, result.Count);

        Console.WriteLine($"Message: {message}");

        var messageBytes = Encoding.UTF8.GetBytes(message);

        foreach (var s in sockets)
        {
            if (s.State == WebSocketState.Open)
            {
                await s.SendAsync(
                    new ArraySegment<byte>(messageBytes),
                    WebSocketMessageType.Text,
                    true,
                    CancellationToken.None
                );
            }
        }
    }
});

// Room specific websocket

var roomSockets = new Dictionary<string, List<WebSocket>>();

app.Map("/ws/{roomId}", async (HttpContext context, RoomService roomService) =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = 400;
        return;
    }

    // check if room exists
    var roomId = context.Request.RouteValues["roomId"]?.ToString();

    if (roomId == null)
    {
        context.Response.StatusCode = 404;
        return;
    }

    Console.WriteLine($"RoomId: {roomId}");

    if (!roomService.Rooms.Any(r => r.Id == roomId))
    {
        context.Response.StatusCode = 404;
        return;
    }

    var roomSocket = await context.WebSockets.AcceptWebSocketAsync();

    // which room
    var room = roomService.Rooms.First(r => r.Id == roomId);

    Console.WriteLine($"Room: {room.Title}");

    if (!roomSockets.ContainsKey(roomId))
    {
        roomSockets.Add(roomId, new List<WebSocket>());
    }

    roomSockets[roomId].Add(roomSocket);

    Console.WriteLine("Client connected");

    var buffer = new byte[1024 * 4];

    while (roomSocket.State == WebSocketState.Open)
    {
        var result = await roomSocket.ReceiveAsync(
            new ArraySegment<byte>(buffer),
            CancellationToken.None
        );

        if (result.MessageType == WebSocketMessageType.Close)
        {
            roomSockets[roomId].Remove(roomSocket);

            await roomSocket.CloseAsync(
                WebSocketCloseStatus.NormalClosure,
                "Closed by server",
                CancellationToken.None
            );

            Console.WriteLine("Client disconnected");

            break;
        }

        var message = Encoding.UTF8.GetString(buffer, 0, result.Count);

        Console.WriteLine($"Message: {message}");

        var messageBytes = Encoding.UTF8.GetBytes(message);

        foreach (var s in roomSockets[roomId])
        {
            if (s.State == WebSocketState.Open)
            {
                await s.SendAsync(
                    new ArraySegment<byte>(messageBytes),
                    WebSocketMessageType.Text,
                    true,
                    CancellationToken.None
                );
            }
        }
    }
});

app.Run();