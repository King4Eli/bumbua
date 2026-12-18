using UnityEngine;
using UnityEngine.InputSystem;

namespace Bumbua
{
    public partial class HeroLife
    {
        static readonly string[] Tabs = { "Identity", "Suit studio", "Properties", "Contracts" };
        static readonly string[] Paths = { "Superhero", "Antihero", "Supervillain" };
        static readonly string[] Benefits =
        {
            "Protect the public. Earn an extra $125 for every resolved alert.",
            "Work outside the law. Collect a $60 bounty for every hunter you defeat.",
            "Control your holdings. Each property pays an extra $50 per minute. Expect more heat."
        };
        static readonly string[] Services =
        {
            "Restore health, armour and energy.",
            "Collect your car or recall it to the bay.",
            "Restock ammo and armour. Earn $35 per minute."
        };
        static readonly Color Paper = new Color(.93f, .96f, 1f);
        static readonly Color Mint = new Color(.42f, .98f, .8f);
        static readonly Color Dim = new Color(.62f, .71f, .79f);
        static readonly Color Tile = new Color(.09f, .13f, .18f);
        static readonly Color Night = new Color(.035f, .056f, .09f);
        static readonly Color Gold = new Color(1, .78f, .4f);
        GUIStyle label;
        int tab, selected, buttons, count;
        bool accept, wasMuted, wasVisible;
        CursorLockMode cursor;
        string message;
        Design draft;
        Keyboard typing;

        void Open()
        {
            IsOpen = true;
            draft = JsonUtility.FromJson<Design>(JsonUtility.ToJson(data.design));
            message = "";
            selected = 0;
            cursor = Cursor.lockState;
            wasVisible = Cursor.visible;
            wasMuted = AudioListener.pause;
            TimeControl.Paused = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            AudioListener.pause = true;
        }

        void Close()
        {
            EndName();
            if (dirty) Save();
            IsOpen = false;
            // B backs out of the menu and also activates a power during play.
            closedAt = Time.frameCount;
            accept = false;
            TimeControl.Paused = false;
            AudioListener.pause = wasMuted;
            Cursor.lockState = cursor;
            Cursor.visible = wasVisible;
        }

        void EndName()
        {
            if (typing != null) typing.onTextInput -= TypeName;
            typing = null;
        }

        void TypeName(char c)
        {
            if (draft.alias.Length < 12 && (char.IsLetterOrDigit(c) || c == ' ' || c == '-'))
                draft.alias += c;
        }

        void SelectTab(int i)
        {
            EndName();
            tab = (i + Tabs.Length) % Tabs.Length;
            selected = 0;
            message = "";
        }

        void Update()
        {
            if (player == null) return;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            if (!IsOpen)
            {
                if (!TimeControl.Paused && !HeroWheel.Open && !player.Dead &&
                    (kb?.mKey.wasPressedThisFrame == true || pad?.dpad.down.wasPressedThisFrame == true))
                    Open();
                return;
            }
            bool back = kb?.escapeKey.wasPressedThisFrame == true || pad?.buttonEast.wasPressedThisFrame == true;
            bool confirm = kb?.enterKey.wasPressedThisFrame == true || pad?.buttonSouth.wasPressedThisFrame == true;
            if (typing != null)
            {
                if (confirm || back || typing != kb) EndName();
                else if (kb.backspaceKey.wasPressedThisFrame && draft.alias.Length > 0)
                    draft.alias = draft.alias.Substring(0, draft.alias.Length - 1);
                return;
            }
            if (back || kb?.mKey.wasPressedThisFrame == true || pad?.startButton.wasPressedThisFrame == true)
            {
                Close();
                return;
            }
            if (kb?.leftArrowKey.wasPressedThisFrame == true || pad?.leftShoulder.wasPressedThisFrame == true)
                SelectTab(tab - 1);
            if (kb?.rightArrowKey.wasPressedThisFrame == true || pad?.rightShoulder.wasPressedThisFrame == true)
                SelectTab(tab + 1);
            if (count > 0)
            {
                if (kb?.upArrowKey.wasPressedThisFrame == true || pad?.dpad.up.wasPressedThisFrame == true)
                    selected = (selected + count - 1) % count;
                if (kb?.downArrowKey.wasPressedThisFrame == true || pad?.dpad.down.wasPressedThisFrame == true)
                    selected = (selected + 1) % count;
            }
            accept = confirm;
        }

        static void Fill(Rect rect, Color colour)
        {
            GUI.color = colour;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        void Text(float x, float y, float w, string text, int size, Color colour, bool bold = false)
        {
            label.fontSize = size;
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            label.normal.textColor = colour;
            GUI.Label(new Rect(x, y, w, size * 3 + 12), text, label);
        }

        bool Button(float x, float y, float w, string text, bool active = false)
        {
            var rect = new Rect(x, y, w, 42);
            bool focused = selected == buttons++;
            bool hover = rect.Contains(Event.current.mousePosition);
            Fill(rect, active ? Mint : hover ? new Color(.15f, .23f, .29f) : Tile);
            if (focused || hover) Fill(new Rect(x, y, 4, 42), active ? Gold : Mint);
            Text(x + 14, y + 9, w - 22, text, 15, active ? Night : Paper, true);
            bool clicked = GUI.Button(rect, GUIContent.none, GUIStyle.none);
            if (!clicked && !(focused && accept && Event.current.type == EventType.Repaint)) return false;
            EndName();
            accept = false;
            selected = buttons - 1;
            message = "";
            return true;
        }

        void OnGUI()
        {
            if (!IsOpen || Event.current.type == EventType.Layout) return;
            float scale = Mathf.Min(Screen.width / 1024f, Screen.height / 640f);
            if (scale <= 0) return;
            label ??= new GUIStyle(GUI.skin.label) { wordWrap = true, richText = false };
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float w = Screen.width / scale, h = Screen.height / scale;
            Fill(new Rect(0, 0, w, h), new Color(.01f, .02f, .04f, .78f));
            GUI.BeginGroup(new Rect((w - 960) / 2, (h - 572) / 2, 960, 572));
            Fill(new Rect(0, 0, 960, 572), Night);
            Fill(new Rect(0, 0, 960, 4), Mint);
            Text(28, 20, 490, "FIELD OFFICE", 25, Paper, true);
            Text(604, 24, 234, $"WALLET    ${Balance:N0}", 17, Gold, true);
            Text(848, 25, 106, "CLOSE   X", 14, Dim, true);
            if (GUI.Button(new Rect(838, 14, 108, 44), GUIContent.none, GUIStyle.none)) Close();
            for (int i = 0; i < Tabs.Length; i++)
            {
                var r = new Rect(30 + i * 226, 74, 220, 44);
                if (i == tab || r.Contains(Event.current.mousePosition)) Fill(r, Tile);
                Text(r.x + 12, 84, 205, $"0{i+1}    {Tabs[i]}", 16, i == tab ? Mint : Dim, true);
                if (i == tab) Fill(new Rect(r.x, 116, 220, 2), Mint);
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) SelectTab(i);
            }
            buttons = 0;
            switch (tab)
            {
                case 0: ProfilePage(); break;
                case 1: StudioPage(); break;
                case 2: PropertyPage(); break;
                case 3: ContractPage(); break;
            }
            count = buttons;
            selected = Mathf.Clamp(selected, 0, count - 1);
            Fill(new Rect(30, 510, 898, 1), Tile);
            Text(30, 527, 898, !string.IsNullOrEmpty(message) ? message : typing != null
                ? "Enter a name with up to 12 letters or numbers. Press Enter to finish."
                : "Left / Right or LB / RB    Tabs          Up / Down    Select          Enter / A    Use          Esc / B    Close",
                15, string.IsNullOrEmpty(message) ? Dim : Gold);
            GUI.EndGroup();
            GUI.matrix = old;
        }

        bool CanChange()
        {
            if (player.CanFight && !Powers.Transformed) return true;
            message = "Exit your vehicle or return to normal size before changing identity.";
            return false;
        }

        void ProfilePage()
        {
            bool civilian = Active == HeroId.Civilian;
            Text(30, 146, 400, Disguised ? "SECRET IDENTITY" : "ON DUTY", 13, Mint, true);
            Text(30, 172, 415, Powers.Hero.name, 29, Paper, true);
            Text(30, 220, 394, civilian ? "Live as Marcus. Your suit and powers are off."
                : "Switch to street clothes to hide your reputation and powers.", 16, Dim);
            string lastName = data.lastCustom && custom != null ? custom.name : Heroes.Get(data.last).name;
            if (Button(30, 290, 390, civilian ? "Suit up as " + lastName : "Go undercover as Marcus", true) && CanChange())
            {
                Wear(Powers, civilian ? data.last : HeroId.Civilian, civilian && data.lastCustom);
                Close();
                return;
            }
            if (Button(30, 345, 390, civilian ? "Create a hero" : "Change costume"))
            {
                if (civilian) SelectTab(1);
                else if (CanChange())
                {
                    if (customActive)
                    {
                        data.design.colour = data.design.colour % (Palettes.Length - 1) + 1;
                        custom = MakeHero(data.design);
                    }
                    else data.costumes[Index] = (data.costumes[Index] + 1) % Palettes.Length;
                    Wear(Powers, Active, customActive);
                    Close();
                    return;
                }
            }
            Text(30, 411, 390, "Hold Tab or D-pad up to see the full roster and your saved hero.", 15, Dim);
            Text(474, 146, 450, "CHOOSE YOUR PATH", 13, Mint, true);
            for (int i = 0; i < Paths.Length; i++)
            {
                if (!Button(474, 182 + 56 * i, 453, Paths[i], (int)data.path == i)) continue;
                data.path = (Path)i;
                if (custom != null) custom.villain = IsVillain;
                Save();
            }
            Text(474, 367, 440, Benefits[(int)data.path], 17, Paper);
            Text(474, 447, 420, $"Public standing    {Reputation.Value:+0;-0;0}", 15, Dim, true);
        }

        static HeroId NextHero(HeroId id) => (HeroId)((int)id % (Heroes.All.Length - 1) + 1);

        void StudioPage()
        {
            Text(30, 144, 410, "CREATE A PLAYABLE HERO", 13, Mint, true);
            if (Button(30, 174, 397, "Alias     /     " + draft.alias + (typing != null ? "_" : "")))
            {
                typing = Keyboard.current;
                if (typing != null) typing.onTextInput += TypeName;
                else message = "Connect a keyboard to edit the name or keep the default.";
            }
            if (Button(30, 228, 397, "Powers     /     " + Heroes.Get(draft.ability).name)) draft.ability = NextHero(draft.ability);
            if (Button(30, 282, 397, "Model     /     " + Heroes.Get(draft.body).name)) draft.body = NextHero(draft.body);
            if (Button(30, 336, 397, "Colours     /     " + Palettes[draft.colour]))
                draft.colour = draft.colour % (Palettes.Length - 1) + 1;
            if (Button(30, 390, 397, "Headgear     /     " + draft.gear)) draft.gear = (Headgear)(((int)draft.gear + 1) % 6);
            if (Button(30, 444, 397, draft.metallic ? "Finish     /     Metal" : "Finish     /     Fabric")) draft.metallic = !draft.metallic;
            var power = Heroes.Get(draft.ability);
            Color glow = Accents[draft.colour];
            Fill(new Rect(478, 145, 449, 95), Suits[draft.colour]);
            Fill(new Rect(478, 145, 8, 95), glow);
            Text(503, 170, 392, draft.alias.ToUpperInvariant(), 30, draft.colour == 4 ? Night : Paper, true);
            Text(478, 261, 449, $"{power.name}   /   {power.health:0} HP     {power.armor:0} ARMOUR", 16, glow, true);
            for (int j = 0; j < power.powers.Length; j++)
                Text(478, 292 + 23 * j, 452, Hud.PowerHint(power,j), 15, Paper);
            Text(478, 407, 450, "Saving replaces your one custom roster slot.", 14, Dim);
            if (!Button(478, 444, 449, "Save and suit up", true) || !CanChange()) return;
            draft.alias = draft.alias.Trim();
            if (draft.alias.Length == 0) { message = "Choose an alias first."; return; }
            data.design = draft;
            data.created = true;
            custom = MakeHero(draft);
            Wear(Powers, draft.ability, true);
            Close();
        }

        void PropertyPage()
        {
            Text(30, 143, 898, Sandbox ? "FREE ROAM    /    All properties available until you leave free roam"
                : "CITY HOLDINGS    /    Select a property to buy or visit it", 15, Mint, true);
            for (int i = 0; i < Estates.Length; i++)
            {
                float y = 186 + 105 * i;
                bool access = Owned(i) || Sandbox;
                Fill(new Rect(30, y, 4, 80), access ? Mint : Dim);
                Text(52, y, 384, Estates[i], 20, Paper, true);
                Text(52, y + 33, 476, Services[i], 15, Dim);
                Text(544, y + 6, 168, city.District(Door(i)), 14, Mint, true);
                Text(544, y + 34, 164, $"{Vector3.Distance(player.transform.position, Door(i)):0} m", 15, Dim);
                if (Button(727, y + 12, 200, access ? "Visit" : $"Buy   ${Prices[i]:N0}", access)) Property(i);
            }
        }

        void ContractPage()
        {
            Text(30, 146, 427, Powers.Hero.name.ToUpperInvariant() + "    /    CONTRACT", 13, Mint, true);
            Text(30, 176, 432, Job.title, 28, Paper, true);
            Text(30, 225, 420, "01    " + Job.task + $"    {(int)data.progress[Index]}/{Job.goal}", 17, Paper, true);
            Fill(new Rect(30, 265, 388, 7), Tile);
            Fill(new Rect(30, 265, 388 * data.progress[Index] / Job.goal, 7), Mint);
            Text(30, 291, 417, "02    " + Job.finish, 17, SecondStage ? Paper : Dim, true);
            Text(30, 340, 415, $"${Job.reward}    /    Completed {data.cleared[Index]} times", 16, Gold, true);
            Text(30, 402, 402, "Switch characters to change assignments. Each power set keeps its own progress.", 15, Dim);
            Text(477, 146, 450, "FIELD SUPPORT", 13, Mint, true);
            if (director == null) { Text(477, 180, 450, "City services unavailable.", 16, Dim); return; }
            Text(477, 180, 450, director.TeamStatus, 18, Paper, true);
            if (Button(477, 238, 450, "Form or disband team")) director.ToggleTeam();
            Text(477, 311, 445, "Free roam pauses contracts. You can still change heroes and use any property.", 16, Dim);
            if (Button(477, 403, 450, Sandbox ? "Return to story mode" : "Enter free roam", Sandbox))
                director.Sandbox = !Sandbox;
        }
    }
}
