using Newtonsoft.Json;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;

namespace CyberPupsekBot.Games
{
    internal class Roulette
    {
        static readonly ITelegramBotClient bot = new TelegramBotClient("6038220012:AAFtvZFgGTRDsYTPX5wS7FAu4ANWGORIk4Y");

        // Game configuration constants
        private const int MIN_PLAYERS = 2;
        private const int MAX_PLAYERS = 6;
        private const int CHAMBER_SIZE = 6;
        private const int REAL_BULLETS_COUNT = 1;
        private const int SHOT_DELAY_MS = 2000;
        private const int RELOAD_DELAY_MS = 5000;
        private const int RELOAD_MESSAGE_DELAY_MS = 2000;

        // Game description text
        private const string GAME_DESCRIPTION = "Игра: Русская рулетка\n\n" +
            "Соберите от 2 до 6 пользователей и начните игру. " +
            "Каждый игрок по очереди нажимает на кнопку \"Выстрелить\" " +
            "после чего появляется сообщение о том убил ли себя игрок или нет.\n\n" +
            "Если один из игроков умирает, далее игра продолжается, но уже без убитого игрока. " +
            "После того как все кроме одного игрока умерли, игра завершается.\n\n" +
            "Побеждает тот кто не погиб. Удачи в игре!";

        private const string GAME_RULES_SHORT = "Игра: Русская рулетка\n" +
            "Правила: Каждый игрок по очереди нажимает на кнопку \"Выстрелить\". " +
            "Раунд длится до первой смерти. Далее игра продолжается, но уже без убитого игрока. " +
            "Игра продолжается до того как умрут все, кроме одного.";

        [JsonProperty]
        static public List<GameModel>? gameList = new List<GameModel>();

        static InlineKeyboardButton[][] keyboardBasic = new[]
        {
            new[] { new InlineKeyboardButton("btn1") { Text = "Присоединиться", CallbackData = "join_rgame" } },
            new[] { new InlineKeyboardButton("btn2") { Text = "Выйти", CallbackData = "cancel_rgame" } }
        };

        static InlineKeyboardButton[][] keyboardStart = new[]
        {
            new[] { new InlineKeyboardButton("btn1") { Text = "Присоединиться", CallbackData = "join_rgame" } },
            new[] { new InlineKeyboardButton("btn2") { Text = "Выйти", CallbackData = "cancel_rgame" } },
            new[] { new InlineKeyboardButton("btn3") { Text = "Начать", CallbackData = "start_rgame"} }
        };

        static InlineKeyboardButton[][] keyboardGame = new[]
        {
            new [] { new InlineKeyboardButton("btn1") { Text = "Выстрелить", CallbackData = "shoot_rgame"} }
        };

        static internal async Task Start(Update update, CancellationToken cts)
        {
            if(update.Message.Text.ToLower() == "/rgame" || update.Message.Text.ToLower() == "/rgame@syber_pupsek_bot")
            {
                gameList = ReadFile();
                if (!gameList.Any(gm => gm.GameId == update.Message.Chat.Id) || gameList.First(gm => gm.GameId == update.Message.Chat.Id).Status == "Finished")
                {
                    InlineKeyboardMarkup markup = new InlineKeyboardMarkup(keyboardBasic);
                    var message = await bot.SendTextMessageAsync(update.Message.Chat.Id, GAME_DESCRIPTION, replyMarkup: markup, cancellationToken: cts);

                    GameModel gm = new GameModel
                    {
                        RootMessageId = message.MessageId,
                        GameId = update.Message.Chat.Id,
                        Round = 1,
                        Bullets = Bullet.CreateBulletPack(CHAMBER_SIZE, REAL_BULLETS_COUNT),
                        generalRounds = CHAMBER_SIZE,
                        UserNames = new List<string>() { update.Message.From.Username },
                        Ids = new List<long>() { update.Message.From.Id },
                        Status = "Joining"
                    };
                    gameList.Add(gm);
                    UpdateFile();
                    gameList = ReadFile();

                    string playersList = BuildPlayersList(gm.UserNames);
                    await bot.EditMessageTextAsync(update.Message.Chat.Id, message.MessageId,
                        $"{GAME_DESCRIPTION}\n{playersList}", replyMarkup: markup, cancellationToken: cts);
                }
                else
                {
                    var gameInstance = gameList.First(gm => gm.GameId == update.Message.Chat.Id);
                    try
                    {
                        await bot.EditMessageReplyMarkupAsync(gameInstance.GameId, gameInstance.RootMessageId);
                        await bot.SendTextMessageAsync(update.Message.Chat.Id, "Игра была закончена.\nЧтобы начать новую введите команду /rgame");
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Error finishing previous game: {ex.Message}");
                    }

                    try
                    {
                        gameList.Remove(gameList.FirstOrDefault(gm => gm.GameId == update.Message.Chat.Id));
                        System.IO.File.WriteAllText("GameFile.json", JsonConvert.SerializeObject(gameList));
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Error removing game from list: {ex.Message}");
                    }
                }
            }
        }

        /// <summary>
        /// Handles a player joining the game
        /// </summary>
        static internal async Task UpdateGameEventJoin(GameModel gm, Update upd)
        {
            if(gm.UserNames is not null)
            {
                // Only allow joining if under max player limit
                if (gm.UserNames.Count < MAX_PLAYERS)
                {
                    if (!gm.UserNames.Contains(upd.CallbackQuery.From.Username))
                    {
                        gm.UserNames.Add(upd.CallbackQuery.From.Username);
                        gm.Ids.Add(upd.CallbackQuery.From.Id);
                        gameList.First(gm => gm.GameId == upd.CallbackQuery.Message.Chat.Id).UserNames = gm.UserNames;
                        gameList.First(gm => gm.GameId == upd.CallbackQuery.Message.Chat.Id).Ids = gm.Ids;
                        UpdateFile();
                    }
                }

                // Enable start button once minimum players joined
                if (gm.UserNames.Count > 1)
                {
                    try
                    {
                        string playersList = BuildPlayersList(gm.UserNames);
                        await bot.EditMessageTextAsync(upd.CallbackQuery.Message.Chat.Id, gm.RootMessageId,
                            $"{GAME_DESCRIPTION}\n\nСписок игроков: \n{playersList}", replyMarkup: keyboardStart);
                        await bot.EditMessageReplyMarkupAsync(upd.CallbackQuery.Message.Chat.Id, gm.RootMessageId, keyboardStart);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Error updating game join message: {ex.Message}");
                    }
                }
            }
        }

        /// <summary>
        /// Handles a player leaving the game before it starts
        /// </summary>
        static internal async Task UpdateGameEventCancel(GameModel gm, Update upd)
        {
            gameList = ReadFile();
            if(gm is not null)
            {
                if (gm.UserNames is not null)
                {
                    gm.UserNames.Remove(upd.CallbackQuery.From.Username);
                    gm.Ids.Remove(upd.CallbackQuery.From.Id);
                    gameList.First(gm => gm.GameId == upd.CallbackQuery.Message.Chat.Id).UserNames = gm.UserNames;
                    gameList.First(gm => gm.GameId == upd.CallbackQuery.Message.Chat.Id).Ids = gm.Ids;
                    UpdateFile();

                    string playersList = BuildPlayersList(gm.UserNames);
                    try
                    {
                        await bot.EditMessageTextAsync(upd.CallbackQuery.Message.Chat.Id, gm.RootMessageId,
                            $"{GAME_RULES_SHORT}\nСписок игроков:\n{playersList}", replyMarkup: keyboardBasic);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Error updating game cancel message: {ex.Message}");
                    }

                    if (gm.UserNames.Count == 0)
                    {
                        try
                        {
                            await bot.DeleteMessageAsync(upd.CallbackQuery.Message.Chat.Id, gm.RootMessageId);
                            await bot.SendTextMessageAsync(upd.CallbackQuery.Message.Chat.Id, "Игра отменена");
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"Error deleting game when all players left: {ex.Message}");
                        }
                        gameList.Remove(gameList.First(gm => gm.GameId == upd.CallbackQuery.Message.Chat.Id));
                        UpdateFile();
                    }
                }
                else
                {
                    gameList.Remove(gameList.FirstOrDefault(e => e.GameId == upd.CallbackQuery.Message.Chat.Id));
                }
            }
        }

        /// <summary>
        /// Reads the game list from the JSON file
        /// </summary>
        static internal List<GameModel> ReadFile()
        {
            try
            {
                var lines = System.IO.File.ReadAllText("GameFile.json");
                var list = JsonConvert.DeserializeObject<List<GameModel>>(lines);
                return list ?? new List<GameModel>();
            }
            catch (FileNotFoundException)
            {
                // File doesn't exist yet, return empty list
                return new List<GameModel>();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error reading game file: {ex.Message}");
                return new List<GameModel>();
            }
        }

        /// <summary>
        /// Saves the current game list to the JSON file
        /// </summary>
        static internal void UpdateFile()
        {
            var json = JsonConvert.SerializeObject(gameList);
            System.IO.File.WriteAllText("GameFile.json", json);
        }

        /// <summary>
        /// Builds a formatted string with the list of players
        /// </summary>
        private static string BuildPlayersList(List<string> userNames)
        {
            if (userNames == null || !userNames.Any())
                return string.Empty;

            StringBuilder sb = new StringBuilder();
            foreach (var userName in userNames)
            {
                sb.Append($"@{userName}\n");
            }
            return sb.ToString();
        }

        /// <summary>
        /// Calculates coin reward for winner and penalty for death based on player count
        /// </summary>
        /// <returns>Tuple of (winReward, deathPenalty)</returns>
        private static (int winReward, int deathPenalty) CalculateCoinValues(int playerCount)
        {
            return playerCount switch
            {
                1 => (1, 1),
                2 => (2, 1),
                3 => (3, 1),
                4 => (4, 2),
                5 => (5, 2),
                6 => (6, 3),
                _ => (1, 1) // Default fallback
            };
        }

        /// <summary>
        /// Starts the game after enough players have joined
        /// </summary>
        static internal async Task UpdateGameEventStart(GameModel gm, Update upd, CancellationToken cts)
        {
            await bot.SendTextMessageAsync(gm.GameId, "Заряжайте револьвер!");
            await bot.EditMessageReplyMarkupAsync(gm.GameId, gm.RootMessageId);

            Random rnd = new Random();
            gm.UserNames = gm.UserNames.OrderBy(x => rnd.Next()).ToList();
            var gmI = gameList.First(gm => gm.GameId == upd.CallbackQuery.Message.Chat.Id);

            gmI.UserNames = gm.UserNames;
            gmI.TurnUsername = gm.UserNames[gm.indexUserNames];
            gmI.Status = "Game";
            
            InlineKeyboardMarkup markup = new InlineKeyboardMarkup(keyboardGame);
            StringBuilder sb = new StringBuilder();
            var mes = await bot.SendTextMessageAsync(gm.GameId, "Очередь игрока: @" + gm.TurnUsername, replyMarkup: markup, cancellationToken: cts);

            // Calculate coin rewards/penalties based on number of players
            (int winReward, int deathPenalty) = CalculateCoinValues(gmI.Ids.Count);
            gmI.AppendCoins = winReward;
            gmI.RemoveCoins = deathPenalty;

            gmI.RootMessageId = mes.MessageId;
            UpdateFile();
        }

        /// <summary>
        /// Processes a player's turn when they attempt to shoot
        /// </summary>
        static internal async Task TryShooting(GameModel gm, Update upd, CancellationToken cts)
        {
            if (gm.Ids.Count > 0)
            {
                var gmI = gameList.First(gm => gm.GameId == upd.CallbackQuery.Message.Chat.Id);

                if (upd.CallbackQuery.From.Username == gmI.TurnUsername)
                {
                    try
                    {
                        await bot.EditMessageReplyMarkupAsync(gmI.GameId, gmI.RootMessageId);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Error editing message markup: {ex.Message}");
                    }

                    if (gm.Bullets[gm.indexBullets].IsReal == false)
                    {
                        await Task.Delay(SHOT_DELAY_MS, cts);
                        await bot.SendTextMessageAsync(upd.CallbackQuery.Message.Chat.Id, "Патрон холостой");
                    }
                    else
                    {
                        await Task.Delay(SHOT_DELAY_MS, cts);
                        await bot.SendTextMessageAsync(upd.CallbackQuery.Message.Chat.Id,
                            $"Патрон реальный\n\nИгрок @{upd.CallbackQuery.From.Username} погиб\n-{gmI.RemoveCoins} монеты");
                        await CoinData.DecCoins(upd.CallbackQuery.From.Id, gmI.RemoveCoins);
                        gmI.UserNames.Remove(upd.CallbackQuery.From.Username);
                        gmI.Ids.Remove(upd.CallbackQuery.From.Id);
                        UpdateFile();
                    }

                    gameList = ReadFile();
                    gmI = gameList.First(gm => gm.GameId == upd.CallbackQuery.Message.Chat.Id);

                    if (gmI.UserNames.Count == 1)
                    {
                        await Task.Delay(SHOT_DELAY_MS, cts);
                        await bot.SendTextMessageAsync(upd.CallbackQuery.Message.Chat.Id,
                            $"Игра окончена\nПобедил: @{gmI.UserNames[0]}\nНачислено: {gmI.AppendCoins} монет");
                        await CoinData.IncCoins(gmI.Ids[0], gmI.AppendCoins);
                        gameList.Remove(gmI);
                        UpdateFile();
                    }
                    else
                    {
                        gmI = gameList.First(gm => gm.GameId == upd.CallbackQuery.Message.Chat.Id);

                        gmI.indexUserNames++;
                        if (gmI.indexUserNames >= gmI.UserNames.Count())
                        {
                            gmI.indexUserNames = 0;
                        }

                        gmI.TurnUsername = gmI.UserNames[gmI.indexUserNames];
                        gmI.indexBullets++;

                        if (gmI.indexBullets >= gmI.Bullets.Count())
                        {
                            gmI.indexBullets = 0;
                            gmI.Bullets = Bullet.CreateBulletPack(CHAMBER_SIZE, REAL_BULLETS_COUNT);
                            await Task.Delay(RELOAD_DELAY_MS, cts);
                            await bot.SendTextMessageAsync(upd.CallbackQuery.Message.Chat.Id, "Револьвер перезаряжен, \n\nпродолжайте стрелять...");
                            await Task.Delay(RELOAD_MESSAGE_DELAY_MS, cts);
                        }

                        InlineKeyboardMarkup markup = new InlineKeyboardMarkup(keyboardGame);
                        var mes = await bot.SendTextMessageAsync(gm.GameId, $"Очередь игрока: @{gmI.TurnUsername}", replyMarkup: markup, cancellationToken: cts);
                        gmI.RootMessageId = mes.MessageId;
                        UpdateFile();
                    }
                }
            }
            else
            {
                await bot.SendTextMessageAsync(gm.GameId, "Похоже все умерли, жалко", cancellationToken: cts);
                gameList.Remove(gameList.First(gm => gm.GameId == upd.CallbackQuery.Message.Chat.Id));
                UpdateFile();
            }
        }
    }
}
