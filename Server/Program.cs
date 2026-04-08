using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

class Server
{
    private const int DEFAULT_BUFLEN = 512;
    private const int DEFAULT_PORT = 27015;

    // черга тепер зберігає точну кількість отриманих байт !!!
    private static ConcurrentQueue<(Socket client, byte[] data, int length)> messageQueue = new ConcurrentQueue<(Socket, byte[], int)>();

    static async Task Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.InputEncoding = Encoding.UTF8;

        Console.Title = "SERVER SIDE";
        Console.WriteLine("Процес сервера запущено!");

        try
        {
            var ipAddress = IPAddress.Any;
            var localEndPoint = new IPEndPoint(ipAddress, DEFAULT_PORT);

            var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            listener.Bind(localEndPoint);
            listener.Listen(10);
            Console.WriteLine("Починається прослуховування інформації від клієнта.\nБудь ласка, запустіть клієнтську програму!");

            var clientSocket = await listener.AcceptAsync();
            Console.WriteLine("Підключення з клієнтською програмою встановлено успішно!");

            listener.Close();

            // обробка повідомлень у окремому таску
            _ = ProcessMessages();

            var buffer = new byte[DEFAULT_BUFLEN];

            while (true)
            {
                int bytesReceived = await clientSocket.ReceiveAsync(buffer);
                if (bytesReceived > 0)
                {
                    // !!! копіюються тільки отримані байти
                    var messageBytes = new byte[bytesReceived];
                    Buffer.BlockCopy(buffer, 0, messageBytes, 0, bytesReceived);

                    messageQueue.Enqueue((clientSocket, messageBytes, bytesReceived));

                    var message = Encoding.UTF8.GetString(messageBytes);
                    Console.WriteLine($"Додано повідомлення до черги: {message} ({bytesReceived} байт)");
                }
                else
                {
                    Console.WriteLine("Клієнт закрив з'єднання.");
                    break;
                }
            }

            clientSocket.Close();
            Console.WriteLine("Процес сервера завершує свою роботу!");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Сталася помилка: {ex.Message}");
        }
    }

    private static async Task ProcessMessages()
    {
        while (true)
        {
            if (messageQueue.TryDequeue(out var item))
            {
                var (clientSocket, data, length) = item;

                // !!! тут використовується точна довжина
                var message = Encoding.UTF8.GetString(data, 0, length);
                string response = "";

                if (message.Contains("погода"))
                {
                    Weather weather = new();
                    response = await weather.GetWeatherAsync(message);
                }
                else
                {
                    Currency currency = new();
                    switch (message.ToLower())
                    {
                        case "час":
                            response = DateTime.Now.ToString("HH:mm:ss");
                            break;
                        case "дата":
                            response = DateTime.Now.Date.ToString("d");
                            break;
                        case "курс євро":
                            response = await currency.GetEuroRateAsync();
                            break;
                        case "курс долара":
                            response = await currency.GetUsdRateAsync();
                            break;
                        case "курс ефіру":
                            response = await currency.GetETHRateAsync();
                            break;
                        case "курс біткоїну":
                            response = await currency.GetBTCRateAsync();
                            break;
                        default:
                            response = "Невідома команда";
                            break;
                    }
                }

                Console.WriteLine($"Процес клієнта надіслав повідомлення: {message}");

                var responseBytes = Encoding.UTF8.GetBytes(response);
                await clientSocket.SendAsync(responseBytes);
                Console.WriteLine($"Процес сервера надсилає відповідь: {response}");
            }
            await Task.Delay(100); // трохи відпочиваємо перед перевіркою черги, бо інакше буде сильне навантаження на процесор
        }
    }
}


internal class Currency
{
    static HttpClient client = new();

    static Currency()
    {
        client.DefaultRequestHeaders.Add("X-CMC_PRO_API_KEY", "25651dc954684cc7b96216b39b287f86");
    }

    public async Task<string> GetEuroRateAsync()
    {
        string json = await client.GetStringAsync("https://api.privatbank.ua/p24api/pubinfo?exchange&coursid=11");

        using var jsonDoc = JsonDocument.Parse(json);
        var euro = jsonDoc.RootElement
                .EnumerateArray()
                .FirstOrDefault(e => e.GetProperty("ccy").GetString() == "EUR");

        string buy = euro.GetProperty("buy").GetString()!;
        string sale = euro.GetProperty("sale").GetString()!;

        return $"Курс евро: покупка - {buy}; продажа - {sale}";

    }

    public async Task<string> GetUsdRateAsync()
    {
        string json = await client.GetStringAsync("https://api.privatbank.ua/p24api/pubinfo?exchange&coursid=11");

        using var jsonDoc = JsonDocument.Parse(json);
        var euro = jsonDoc.RootElement
                .EnumerateArray()
                .FirstOrDefault(e => e.GetProperty("ccy").GetString() == "USD");

        string buy = euro.GetProperty("buy").GetString()!;
        string sale = euro.GetProperty("sale").GetString()!;

        return $"Курс доллара: покупка - {buy}; продажа - {sale}";

    }

    public async Task<string> GetBTCRateAsync()
    {
        string url = "https://pro-api.coinmarketcap.com/v1/cryptocurrency/quotes/latest?symbol=BTC";
        string json = await client.GetStringAsync(url);

        using var jsonDoc = JsonDocument.Parse(json);
        var price = jsonDoc.RootElement
                .GetProperty("data")
                .GetProperty("BTC")
                .GetProperty("quote")
                .GetProperty("USD")
                .GetProperty("price")
                .GetDecimal();

        return $"Курс биткоина: ${Math.Round(price, 2)}";
    }

    public async Task<string> GetETHRateAsync()
    {
        string url = "https://pro-api.coinmarketcap.com/v1/cryptocurrency/quotes/latest?symbol=ETH";
        string json = await client.GetStringAsync(url);

        using var jsonDoc = JsonDocument.Parse(json);
        var price = jsonDoc.RootElement
                .GetProperty("data")
                .GetProperty("ETH")
                .GetProperty("quote")
                .GetProperty("USD")
                .GetProperty("price")
                .GetDecimal();

        return $"Курс ефіру : ${Math.Round(price, 2)}";
    }
}


internal class Weather
{
    static HttpClient client = new();
    public async Task<string> GetWeatherAsync(string message)
    {
        string[] splitStr = message.Split(' ');
        string city = string.Join(" ", splitStr.Skip(1));
        string result = "";
        try
        {
            string url = "http://api.openweathermap.org/data/2.5/weather?q=";

            url += city;
            url += ",&units=metric&APPID=7d0ccf8956d380fb8fd8cd99e0cabe40";

            string json = await client.GetStringAsync(url);


            using var jsonDoc = JsonDocument.Parse(json);
            var weatherDescriptionArr = jsonDoc.RootElement
                    .GetProperty("weather")
                    .EnumerateArray();


            string weatherMain = weatherDescriptionArr.First().GetProperty("main").GetString()!;
            string description = weatherDescriptionArr.First().GetProperty("description").GetString()!;


            decimal temp = jsonDoc.RootElement.GetProperty("main").GetProperty("temp").GetDecimal();
            decimal feels_like = jsonDoc.RootElement.GetProperty("main").GetProperty("feels_like").GetDecimal();

            result = $"\nПогода в {city}: погода: {weatherMain} - детальніше: {description} \nТемпература: {temp}°C - відчувається як: {feels_like}°C";
        }
        catch (Exception ex)
        {
                result = $"Не вдалося отримати погоду для {city}: {ex.Message}";
        }
        return result;

    }
}