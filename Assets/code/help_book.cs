using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public static class help_book
{
    public delegate string text_generator();

    /// <summary> Add a help topic to the help book. </summary>
    /// <param name="topic"> The title of the topic. Can be a path of subtopics, seperated by '/'. </param>
    /// <param name="help_text"> Function that will generate the help text to display 
    /// (a generator so the help text can be dynamic). </param>
    public static void add_entry(string topic, text_generator help_text_generator)
    {
        topic parent = root_topic;

        var tree = topic.Split('/');

        // Recurse down the topic tree, adding subtopics if neccassary
        for (int i = 0; i < tree.Length; ++i)
        {
            tree[i] = tree[i].ToLower().capitalize_each_word();
            if (parent.try_get_subtopic(tree[i], out topic t))
                // Find this level of the neirarchy
                parent = t;
            else
                // Create missing intermediate levels of the heirarchy
                parent = new topic(tree[i], parent: parent);

            // If this is the topic corresponding to this entry
            // then set the content text
            if (i == tree.Length - 1)
                parent.generator = help_text_generator;
        }
    }

    public static bool opened_from_options = false;

    public static bool open
    {
        get => open_topic != null;
        set
        {
            if (open_topic.open == value)
                return; // Already correct state

            if (value)
                // Open the root topic
                open_topic = root_topic;
            else
            {
                // Close the current topic
                opened_from_options = false;
                open_topic = null;
            }
        }
    }

    public class topic
    {
        public topic parent { get; private set; }
        public string title { get; private set; }
        public text_generator generator { get; set; }

        public bool try_get_subtopic(string title, out topic t) => _children.TryGetValue(title, out t);

        Dictionary<string, topic> _children = new Dictionary<string, topic>();

        public topic(string title, text_generator generator = null, topic parent = null)
        {
            this.parent = parent;
            this.title = title;
            this.generator = generator;

            if (parent != null)
                parent._children[title] = this;
        }

        public RectTransform ui
        {
            get
            {
                if (_ui == null)
                {
                    // Create the menu & put it in the right place
                    _ui = Resources.Load<RectTransform>("ui/help_book_page").inst(game.canvas.transform);
                    _ui.anchoredPosition = Vector2.zero;

                    // Starts disabled
                    _ui.gameObject.SetActive(false);

                    // Hide the small top-corner buttons in favor of consistent bottom Back / Close buttons
                    var legacy_close = _ui.find_child_recursive("HelpBookClose");
                    if (legacy_close != null) legacy_close.gameObject.SetActive(false);
                    var legacy_back = _ui.find_child_recursive("HelpBookBack");
                    if (legacy_back != null) legacy_back.gameObject.SetActive(false);

                    // Set the content title/text
                    _ui.find_child_recursive("ContentTitle").GetComponent<UnityEngine.UI.Text>().text = title;
                    
                    // Find template subtopic button
                    var button_template = _ui.find_child_recursive("SubtopicButton").GetComponent<UnityEngine.UI.Button>();

                    // Add consistent bottom "Close" and "Back" buttons matching options_menu
                    _nav_close = create_bottom_button(button_template, _ui, "HelpNavClose", "Close",
                        () => { player.current?.force_interaction(null); });

                    if (parent == null)
                    {
                        _nav_back = create_bottom_button(button_template, _ui, "HelpNavBack", "Back", () =>
                        {
                            opened_from_options = false;
                            player.current?.force_interaction(new player.options_menu_interaction());
                        });
                    }
                    else
                    {
                        _nav_back = create_bottom_button(button_template, _ui, "HelpNavBack", "Back",
                            () => { open_topic = parent; });
                    }

                    // Setup subtopic buttons (alphabetical order)
                    var subtopics = new List<topic>(_children.Values);
                    subtopics.Sort((a, b) => a.title.CompareTo(b.title));

                    foreach (var c in subtopics)
                    {
                        // Create a copy of the button in the right container
                        var button = button_template.inst(button_template.transform.parent);

                        // Setup the switch-topic button
                        var c_copy_for_lambda = c;
                        button.GetComponentInChildren<UnityEngine.UI.Text>().text = c.title;
                        button.onClick.AddListener(() => { open_topic = c_copy_for_lambda; });
                    }

                    // Destroy the template
                    Object.Destroy(button_template.gameObject);
                }

                // Position bottom Back / Close buttons consistently (centered Close when Back is hidden)
                bool show_back = parent != null || opened_from_options;
                if (_nav_back != null)
                {
                    _nav_back.gameObject.SetActive(show_back);
                    _nav_back.anchoredPosition = new Vector2(-100f, -8f);
                }
                if (_nav_close != null)
                    _nav_close.anchoredPosition = new Vector2(show_back ? 100f : 0f, -8f);

                // Update content text
                _ui.find_child_recursive("ContentText").GetComponent<UnityEngine.UI.Text>().text = generator();

                return _ui;
            }
        }
        RectTransform _ui;
        RectTransform _nav_back;
        RectTransform _nav_close;

        static RectTransform create_bottom_button(
            UnityEngine.UI.Button template, RectTransform parent_rt,
            string name, string label, UnityEngine.Events.UnityAction on_click)
        {
            var btn = template.inst(parent_rt);
            btn.gameObject.name = name;
            var rt = btn.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(180f, 32f);

            var txt = btn.GetComponentInChildren<UnityEngine.UI.Text>();
            if (txt != null)
            {
                txt.text = label;
                txt.fontSize = 20;
                txt.color = Color.black;
                txt.alignment = TextAnchor.MiddleCenter;
            }

            btn.onClick = new UnityEngine.UI.Button.ButtonClickedEvent();
            btn.onClick.AddListener(on_click);
            return rt;
        }

        public bool open
        {
            get => ui.gameObject.activeInHierarchy;
            set => ui.gameObject.SetActive(value);
        }
    }

    // The top-level help topic, containing all subtopics
    static topic root_topic = new topic("Help topics", () => 
        "Remember, if you don't know how to interact with somthing, look at it " +
        "and check the text in the bottom right of the screen. The possible " +
        "interactions also depend on what (if anything) you have equipped.");

    static topic open_topic
    {
        get
        {
            if (_open_topic == null)
                _open_topic = root_topic;
            return _open_topic;
        }
        set
        {
            // Close old topic
            _open_topic.open = false;

            // Set/open new topic
            _open_topic = value;
            if (_open_topic != null)
                _open_topic.open = true;
        }
    }
    static topic _open_topic;
}
