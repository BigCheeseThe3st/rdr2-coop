// The game's own poker screen for a guest at the host's table (0.9.3-beta.12): the players' portraits, money and cards,
// the board, the pot and the bet control are the game's minigame HUD, filled in the way its poker_sp fills them
// (1491.50: flow block -1534086282, state machine -1631983120, data under "MinigamesDataStore"), and the moves are its
// button prompts with its own poker keys. Only for a guest: the host's own poker_sp shows the host's.
using System;
using System.Collections.Generic;
using System.Linq;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class GamePokerHud
    {
        const uint Flow = unchecked((uint)-1534086282), Machine = unchecked((uint)-1631983120);
        const ulong AddString = 7025556166777420717, WriteString = 16266214806278811369, PromptText = 6759949783219178967;
        const int Frontend = 2, RetryMs = 30_000, LeaveHoldMs = 700, RepeatMs = 140, RepeatAfterMs = 450;

        static readonly uint Bet = MISC.GET_HASH_KEY("INPUT_MINIGAME_POKER_BET"), FoldKey = MISC.GET_HASH_KEY("INPUT_MINIGAME_POKER_FOLD"),
            Alter = MISC.GET_HASH_KEY("INPUT_MINIGAME_CHANGE_BET_AXIS_Y"), More = MISC.GET_HASH_KEY("INPUT_MINIGAME_INCREASE_BET"),
            Less = MISC.GET_HASH_KEY("INPUT_MINIGAME_DECREASE_BET"), Quit = MISC.GET_HASH_KEY("INPUT_MINIGAME_QUIT"),
            InMinigame = MISC.GET_HASH_KEY("HUD_CTX_IN_MINIGAME");

        sealed class Row { public uint Root, Active, State, Money, Enabled; public readonly uint[] Cards = new uint[2]; }

        ulong _flow;
        uint _store, _totals, _potText, _potMoney, _betShown, _betText, _betLess, _betMore;
        readonly uint[] _board = new uint[5];
        readonly Dictionary<int, Row> _rows = new Dictionary<int, Row>();
        uint _playerData, _playerList;
        long _openMs;
        int _shown = -1;
        bool _entered;
        long _askedMs;
        int _asks;
        ulong _answer;
        public bool Up => _entered;     // the game's screen shows; it can take a while to load

        int _betPrompt, _foldPrompt, _alterPrompt, _quitPrompt;
        string _betLabel;
        int _put;
        bool _myTurn, _sent;
        long _sentMs, _quitMs = -1, _stepMs, _heldMs = -1;

        static uint Id(ulong v) => (uint)v;          // these are 32-bit; the upper half can be left over from the last call
        static uint Str(uint parent, string name, string text) => (uint)Function.Call<ulong>(AddString, parent, name, text);
        // Text people read goes in as the game's own literal string; texture names go in as they are.
        static void Words(uint entry, string text) => Function.Call(WriteString, entry, new InputArgument(Ui.Literal(text)));

        public void Open(long now)
        {
            if (_store != 0) return;
            _openMs = now; _entered = false; _shown = -1;
            _asks = 0; _answer = 0;
            Ask(now);
            _store = Id(DATABINDING._DATABINDING_ADD_DATA_CONTAINER_FROM_PATH("", "MinigamesDataStore"));
            uint settings = DATABINDING._DATABINDING_ADD_DATA_CONTAINER(_store, "gameSettings");
            Str(settings, "gameTokenSetTextureDictionary", PokerCards.FaceDict);
            _totals = DATABINDING._DATABINDING_ADD_DATA_CONTAINER(_store, "totalsStack");
            DATABINDING._DATABINDING_ADD_DATA_BOOL(_totals, "isVisible", true);
            uint texts = DATABINDING._DATABINDING_ADD_DATA_CONTAINER(_totals, "totalsTextItemData");
            uint items = Id(DATABINDING._DATABINDING_ADD_UI_ITEM_LIST(_totals, "totalsItemArray"));
            DATABINDING._DATABINDING_CLEAR_BINDING_ARRAY(items);
            uint tokens = Id(DATABINDING._DATABINDING_ADD_UI_ITEM_LIST(_totals, "communityGameTokenItemArray"));
            uint tokenData = DATABINDING._DATABINDING_ADD_DATA_CONTAINER(_totals, "communityGameTokenItemData");
            DATABINDING._DATABINDING_CLEAR_BINDING_ARRAY(tokens);
            for (int i = 0; i < 5; i++) _board[i] = Card(tokens, tokenData, i, "single_game_token_big");
            DATABINDING._DATABINDING_INSERT_UI_ITEM_TO_LIST_FROM_CONTEXT_STRING_ALIAS(items, 0, "community_cards", _totals);
            uint pot = DATABINDING._DATABINDING_ADD_DATA_CONTAINER(texts, "0");
            DATABINDING._DATABINDING_INSERT_UI_ITEM_TO_LIST_FROM_CONTEXT_STRING_ALIAS(items, 1, "money_with_text", pot);
            _potMoney = Str(pot, "moneyText", "");
            _potText = Str(pot, "text", "");
            uint players = DATABINDING._DATABINDING_ADD_DATA_CONTAINER(_store, "playerStack");
            _playerData = DATABINDING._DATABINDING_ADD_DATA_CONTAINER(players, "playerData");
            _playerList = Id(DATABINDING._DATABINDING_ADD_UI_ITEM_LIST(players, "playerList"));
            DATABINDING._DATABINDING_ADD_DATA_BOOL(players, "isVisible", true);
            DATABINDING._DATABINDING_CLEAR_BINDING_ARRAY(_playerList);
            uint bet = DATABINDING._DATABINDING_ADD_DATA_CONTAINER(_store, "bettingControl");
            _betShown = Id(DATABINDING._DATABINDING_ADD_DATA_BOOL(bet, "isVisible", false));
            _betText = Str(bet, "text", "");
            _betLess = Id(DATABINDING._DATABINDING_ADD_DATA_BOOL(bet, "isLeftArrowVisible", false));
            _betMore = Id(DATABINDING._DATABINDING_ADD_DATA_BOOL(bet, "isRightArrowVisible", false));
            uint timer = DATABINDING._DATABINDING_ADD_DATA_CONTAINER(_store, "centralScoretimer");
            DATABINDING._DATABINDING_ADD_DATA_BOOL(timer, "isVisible", false);
            HUD._ENABLE_HUD_CONTEXT(InMinigame);
            _quitPrompt = Prompt(Quit, "Leave (hold)");
        }

        // The handle goes back to the game as it came, all 64 bits, and the wait has no end, both as in poker_sp: cut to 32
        // bits and given 6 s, the screen didn't load for the first guest who tried (30 Dec; which of the two it was isn't known).
        unsafe void Ask(long now)
        {
            ulong old = _flow;
            if (old != 0) UISTATEMACHINE._UIFLOWBLOCK_RELEASE((ulong)&old);
            _flow = UISTATEMACHINE._UIFLOWBLOCK_REQUEST(Flow);
            _askedMs = now;
            _asks++;
            if (_asks <= 5) CoopScript.Log($"game poker: asked for the game's poker screen ({_asks}), flow {_flow:X}, {now - _openMs} ms after sitting down, last answer {_answer:X}");
        }

        static uint Card(uint list, uint data, int i, string look)
        {
            uint c = DATABINDING._DATABINDING_ADD_DATA_CONTAINER(data, i.ToString());
            uint texture = Str(c, "textureName", "");
            DATABINDING._DATABINDING_INSERT_UI_ITEM_TO_LIST_FROM_CONTEXT_STRING_ALIAS(list, i, look, c);
            return texture;
        }

        Row Player(int seat)
        {
            if (_rows.TryGetValue(seat, out var r)) return r;
            uint p = DATABINDING._DATABINDING_ADD_DATA_CONTAINER(_playerData, seat.ToString());
            r = new Row { Root = p };
            Str(p, "playerIconTextureDictionary", "minigames_hud");
            Str(p, "playerIconTextureName", "avatar_generic");
            r.Enabled = Id(DATABINDING._DATABINDING_ADD_DATA_BOOL(p, "isEnabled", true));
            DATABINDING._DATABINDING_ADD_DATA_BOOL(p, "isVisible", true);
            r.Active = Id(DATABINDING._DATABINDING_ADD_DATA_BOOL(p, "isActivePlayer", false));
            r.State = Str(p, "stateText", " ");
            r.Money = Str(p, "moneyText", "");
            DATABINDING._DATABINDING_ADD_DATA_BOOL(p, "isMoneyTextVisible", true);
            DATABINDING._DATABINDING_ADD_DATA_BOOL(p, "isDealer", false);
            DATABINDING._DATABINDING_ADD_DATA_INT(p, "turnTimerValue", uint.MaxValue);   // -1: none
            DATABINDING._DATABINDING_INSERT_UI_ITEM_TO_LIST_FROM_CONTEXT_STRING_ALIAS(_playerList, _rows.Count, "player_stack_item", p);
            uint hand = DATABINDING._DATABINDING_ADD_DATA_CONTAINER(p, "playerHandData");
            uint list = Id(DATABINDING._DATABINDING_ADD_UI_ITEM_LIST(p, "playerHandList"));
            DATABINDING._DATABINDING_CLEAR_BINDING_ARRAY(list);
            for (int i = 0; i < 2; i++) r.Cards[i] = Card(list, hand, i, "single_game_token");
            _rows[seat] = r;
            return r;
        }

        /// <summary>Every tick at the table. Returns the move picked this tick ("type amount"), "leave", or null.</summary>
        public string Tick(GamePokerView view, bool keys, long now)
        {
            if (_store == 0) return null;
            if (!_entered)
            {
                _answer = UISTATEMACHINE._UIFLOWBLOCK_IS_LOADED(_flow);
                if ((uint)_answer != 0)
                {
                    UISTATEMACHINE._UIFLOWBLOCK_ENTER(_flow, MISC.GET_HASH_KEY(PokerCards.FaceDict));
                    UISTATEMACHINE.UI_STATE_MACHINE_CREATE(Machine, _flow);
                    _entered = true;
                    CoopScript.Log($"game poker: the game's poker screen is up ({now - _openMs} ms, asked {_asks}x)");
                }
                else if (now - _askedMs > RetryMs) Ask(now);
            }
            if (view.Version != _shown && view.Seats.Count == GamePokerMsg.Seats) { _shown = view.Version; Fill(view); }
            return Keys(view, keys, now);
        }

        void Fill(GamePokerView view)
        {
            for (int i = 0; i < 5; i++) Function.Call(WriteString, _board[i], GamePokerMsg.Face(view.Board[i]) ?? "");
            Words(_potText, "Pot");
            Words(_potMoney, view.Cash(view.PotShown));
            // Ourselves first, then round the table.
            for (int n = 0; n < GamePokerMsg.Seats; n++)
            {
                int i = (view.You + n) % GamePokerMsg.Seats;
                var s = view.Seats[i];
                bool there = s.Status != -1 || s.Stack > 0;
                if (!there && !_rows.ContainsKey(i)) continue;
                var r = Player(i);
                DATABINDING._DATABINDING_WRITE_DATA_BOOL(r.Enabled, there && s.Status != 1);
                DATABINDING._DATABINDING_WRITE_DATA_BOOL(r.Active, i == view.Turn);
                Words(r.State, there ? view.SeatText(i) : "Left");
                Words(r.Money, there ? view.Cash(s.Stack) : " ");
                for (int c = 0; c < 2; c++) Function.Call(WriteString, r.Cards[c], s.Status != 1 && s.Cards.Length == 4 ? GamePokerMsg.Face(s.Cards.Substring(2 * c, 2)) : "");
            }
        }

        // ---- the moves ----

        public static int Prompt(uint input, string text)
        {
            int p = HUD._UI_PROMPT_REGISTER_BEGIN();
            HUD._UI_PROMPT_SET_CONTROL_ACTION(p, input);
            Function.Call(PromptText, p, new InputArgument(Ui.Literal(text)));
            HUD._UI_PROMPT_SET_STANDARD_MODE(p, false);
            HUD._UI_PROMPT_REGISTER_END(p);
            HUD._UI_PROMPT_SET_ENABLED(p, true);
            HUD._UI_PROMPT_SET_VISIBLE(p, true);
            return p;
        }

        public static void Gone(ref int prompt)
        {
            if (prompt != 0 && HUD._UI_PROMPT_IS_VALID(prompt)) HUD._UI_PROMPT_DELETE(prompt);
            prompt = 0;
        }

        string Keys(GamePokerView view, bool keys, long now)
        {
            if (keys && Down(Quit)) { if (_quitMs < 0) _quitMs = now; if (now - _quitMs >= LeaveHoldMs) return "leave"; }
            else _quitMs = -1;
            bool turn = view.MyTurn;
            if (turn != _myTurn) { _myTurn = turn; _sent = false; _put = view.MinPut; if (!turn) EndTurn(); }
            if (_sent && now - _sentMs > 5000) _sent = false;   // still our turn: the move got lost, or it's our turn again
            if (!turn || _sent) return null;
            if (_betPrompt == 0)
            {
                _betLabel = null;
                _betPrompt = Prompt(Bet, "Check");
                if (view.ToCall > 0) _foldPrompt = Prompt(FoldKey, "Fold");
                if (view.MaxPut > view.MinPut) _alterPrompt = Prompt(Alter, "Change bet");
            }
            int old = _put;
            _put = Math.Max(view.MinPut, Math.Min(view.MaxPut, _put));
            int dir = !keys ? 0 : Down(More) ? 1 : Down(Less) ? -1 : Math.Sign(Axis());
            if (dir == 0) _heldMs = -1;
            else if (_heldMs < 0) { _heldMs = _stepMs = now; _put = view.StepPut(_put, dir); }
            else if (now - _heldMs >= RepeatAfterMs && now - _stepMs >= RepeatMs) { _stepMs = now; _put = view.StepPut(_put, dir); }
            string label = view.PutLabel(_put);
            if (label != _betLabel || old != _put)
            {
                _betLabel = label;
                Function.Call(PromptText, _betPrompt, new InputArgument(Ui.Literal(label)));
                Words(_betText, label);
                DATABINDING._DATABINDING_WRITE_DATA_BOOL(_betShown, true);
                DATABINDING._DATABINDING_WRITE_DATA_BOOL(_betLess, _put > view.MinPut);
                DATABINDING._DATABINDING_WRITE_DATA_BOOL(_betMore, _put < view.MaxPut);
            }
            string move = !keys ? null : Pressed(Bet) ? view.PutAction(_put) : view.ToCall > 0 && Pressed(FoldKey) ? $"{GamePokerMsg.Fold} 0" : null;
            if (move != null) { _sent = true; _sentMs = now; EndTurn(); }
            return move;
        }

        static bool Down(uint input) => PAD.IS_CONTROL_PRESSED(Frontend, input) || PAD.IS_DISABLED_CONTROL_PRESSED(Frontend, input);
        static bool Pressed(uint input) => PAD.IS_CONTROL_JUST_PRESSED(Frontend, input) || PAD.IS_DISABLED_CONTROL_JUST_PRESSED(Frontend, input);
        static float Axis() { float v = -PAD.GET_CONTROL_NORMAL(Frontend, Alter); return Math.Abs(v) < 0.5f ? 0f : v; }

        void EndTurn()
        {
            Gone(ref _betPrompt); Gone(ref _foldPrompt); Gone(ref _alterPrompt);
            _heldMs = -1;
            if (_store != 0) DATABINDING._DATABINDING_WRITE_DATA_BOOL(_betShown, false);
        }

        /// <summary>We got up: the game's screen and prompts away, the way poker_sp puts them away.</summary>
        public unsafe void Close()
        {
            if (_store == 0) return;
            EndTurn();
            Gone(ref _quitPrompt);
            HUD._DISABLE_HUD_CONTEXT(InMinigame);
            foreach (var r in _rows.Values) DATABINDING._DATABINDING_REMOVE_DATA_ENTRY(r.Root);
            _rows.Clear();
            if (_entered) UISTATEMACHINE.UI_STATE_MACHINE_DESTROY(Machine);
            ulong flow = _flow;
            UISTATEMACHINE._UIFLOWBLOCK_RELEASE((ulong)&flow);
            if (DATABINDING.DATABINDING_IS_ENTRY_VALID(_store)) DATABINDING._DATABINDING_REMOVE_DATA_ENTRY(_store);
            _store = 0; _flow = 0; _entered = false; _shown = -1; _myTurn = _sent = false; _quitMs = -1;
        }
    }
}
