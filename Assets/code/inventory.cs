using System.Collections.Generic;
using UnityEngine;

public interface IItemCollection
{
    Dictionary<item, int> contents();
    bool add(item i, int count);
    bool remove(item i, int count);
}

// "Of course, that's the business we are in as a common language 
// runtime, but we haven't got around to doing it for MI yet"
public static class item_collection_extensions
{
    public static bool contains(this IItemCollection col, item i, int count = 1)
    {
        long found = 0;
        foreach (var kv in col.contents())
            if (kv.Key.name == i.name)
            {
                found += kv.Value;
                if (found >= count)
                    return true;
            }

        return false;
    }

    public static bool remove(this IItemCollection col, string item_name, int count)
    {
        return col.remove(Resources.Load<item>("items/" + item_name), count);
    }

    public static int remove_all(this IItemCollection col, item item)
    {
        int count = col.count(item);
        col.remove(item, count);
        return count;
    }

    public static int remove_all(this IItemCollection col, string item_name)
    {
        return col.remove_all(Resources.Load<item>("items/" + item_name));
    }

    public static bool add(this IItemCollection col, string item_name, int count)
    {
        return col.add(Resources.Load<item>("items/" + item_name), count);
    }

    public static int count(this IItemCollection col, item i)
    {
        var cts = col.contents();
        if (cts.TryGetValue(i, out int found))
            return found;
        return 0;
    }

    public static int total_item_count(this IItemCollection col)
    {
        long ret = 0;
        foreach (var kv in col.contents())
            ret += kv.Value;
        return ret > int.MaxValue ? int.MaxValue : (int)ret;
    }

    public static item remove_first(this IItemCollection col)
    {
        foreach (var kv in col.contents())
        {
            if (col.remove(kv.Key, 1))
                return kv.Key;
            return null;
        }
        return null;
    }

    public static item get_first(this IItemCollection col)
    {
        foreach (var kv in col.contents())
            if (kv.Value > 0)
                return kv.Key;
        return null;
    }

    public static void clear(this IItemCollection col)
    {
        var cts = col.contents();
        foreach (var kv in cts)
            col.remove(kv.Key, kv.Value);
    }

    public static bool is_empty(this IItemCollection col)
    {
        foreach (var kv in col.contents())
            if (kv.Key != null && kv.Value > 0)
                return false;
        return true;
    }
}

/// <summary> A simple, dictionary-based
/// implementation of an item collection. </summary>
public class simple_item_collection : IItemCollection
{
    Dictionary<string, int> items = new Dictionary<string, int>();

    public bool empty => items.Count == 0;

    public Dictionary<item, int> contents()
    {
        Dictionary<item, int> ret = new Dictionary<item, int>();
        foreach (var kv in items)
            ret.Add(Resources.Load<item>("items/" + kv.Key), kv.Value);
        return ret;
    }

    public bool add(item i, int count)
    {
        if (i == null || count <= 0) return true;
        if (items.ContainsKey(i.name))
        {
            long sum = (long)items[i.name] + count;
            items[i.name] = sum > int.MaxValue ? int.MaxValue : (int)sum;
        }
        else
            items[i.name] = count;
        return true;
    }

    public bool remove(item i, int count)
    {
        if (items.TryGetValue(i.name, out int found))
        {
            if (found > count)
            {
                items[i.name] -= count;
                return true;
            }
            items.Remove(i.name);
            return found == count;
        }
        else return false;
    }

    public string contents_string()
    {
        string ret = "";
        int i = 0;
        var cts = contents();
        foreach (var kv in cts)
        {
            if (kv.Value > 1) ret += kv.Value + " " + kv.Key.plural;
            else if (kv.Value == 1) ret += "1 " + kv.Key.display_name;
            if (i < cts.Count - 2) ret += ", ";
            else if (i == cts.Count - 2) ret += " and ";
            ++i;
        }
        return ret;
    }
}

public class inventory : networked, IItemCollection
{
    public RectTransform ui_prefab;

    // Static constructor
    static inventory()
    {
        help_book.add_entry("inventory", () =>
            "The inventory can be accessed by pressing " + controls.bind_name(controls.BIND.OPEN_INVENTORY) +
            "\n\nTo equip an item, it must be placed in the toolbar at the top of the inventory." +
            "\n\nIn order to craft, ingredients must be placed in the crafting area on the right hand side." +
            "\n\nItem stacks can be split in half by right clicking."
         );
    }

    void generate_ui()
    {
        // Create the ui element
        _ui = ui_prefab.inst(game.canvas.transform);
        _ui.anchoredPosition = Vector2.zero;

        // Setup the ui slots to link to this inventory
        _slots = _ui.GetComponentsInChildren<inventory_slot>();
        for (int i = 0; i < _slots.Length; ++i)
        {
            var isb = _slots[i].button.gameObject.AddComponent<inventory_slot_button>();
            isb.index = i;
            isb.inventory = this;

            // Initalize ui to empty
            _slots[i].update(null, 0, this);
        }

        // UI starts closed, is opened using the "open" set method
        _ui.gameObject.SetActive(false);
    }

    /// <summary> The ui element representing this inventory. </summary>
    public RectTransform ui
    {
        get
        {
            if (_ui == null) generate_ui();
            return _ui;
        }
    }
    RectTransform _ui;

    /// <summary> The UI slots representing this inventory. </summary>
    inventory_slot[] slots
    {
        get
        {
            if (_slots == null) generate_ui();
            return _slots;
        }
    }
    inventory_slot[] _slots;

    /// <summary> My child networked inventory slots. </summary>
    HashSet<inventory_slot_networked> networked_slots = new HashSet<inventory_slot_networked>();

    public override void on_add_networked_child(networked child)
    {
        if (child is inventory_slot_networked)
            networked_slots.Add(child as inventory_slot_networked);
    }

    public override void on_delete_networked_child(networked child)
    {
        if (child is inventory_slot_networked)
            networked_slots.Remove(child as inventory_slot_networked);
    }

    public inventory_slot_networked nth_slot(int n)
    {
        foreach (var isn in networked_slots)
            if (isn.index == n)
                return isn;
        return null;
    }

    /// <summary> Is the ui element currently active? </summary>
    public bool open
    {
        get => ui.gameObject.activeInHierarchy;
        set => ui.gameObject.SetActive(value);
    }

    /// <summary> Set the item/count in the corresponding slot. </summary>
    public void set_slot(inventory_slot s, string item, int count, bool overwrite = true)
    {
        int slot_index = -1;
        for (int i = 0; i < slots.Length; ++i)
            if (slots[i] == s)
            {
                slot_index = i;
                break;
            }

        if (slot_index < 0)
            throw new System.Exception("Slot not found in inventory!");

        // Look for a non-empty slot to overwrite
        foreach (var isn in networked_slots)
            if (isn.index == slot_index)
            {
                if (!overwrite) return;
                isn.set_item_count_index(Resources.Load<item>("items/" + item), count, slot_index);
                return;
            }

        // Create new networked slot
        var new_slot = (inventory_slot_networked)client.create(
            transform.position, "misc/networked_inventory_slot", this);
        new_slot.set_item_count_index(Resources.Load<item>("items/" + item), count, slot_index);
    }

    /// <summary> Slots with an in-flight server-confirmed delete operation (guards against rapid double-clicks). </summary>
    Dictionary<int, float> pending_slot_ops = new Dictionary<int, float>();

    bool is_slot_pending(int slot_index)
    {
        if (pending_slot_ops.TryGetValue(slot_index, out float started))
        {
            if (Time.unscaledTime - started < 1.0f) return true;
            pending_slot_ops.Remove(slot_index);
        }
        return false;
    }

    void mark_slot_pending(int slot_index) => pending_slot_ops[slot_index] = Time.unscaledTime;
    void clear_slot_pending(int slot_index) => pending_slot_ops.Remove(slot_index);

    /// <summary> Forward a click to the appropriate network slot. </summary>
    public void click_slot(int slot_index, bool right_click)
    {
        // Ensure the ui exists
        if (ui == null)
            throw new System.Exception("UI should create itself!");

        // Prevent duplicate operations on a slot awaiting server confirmation
        if (is_slot_pending(slot_index))
            return;

        var mi = FindObjectOfType<mouse_item>();

        foreach (var isn in networked_slots)
            if (isn.index == slot_index)
            {
                if (isn.is_pending_delete) return;

                if (mi != null)
                {
                    if (mi.item == null || mi.count <= 0) return;

                    if (isn.item_name == mi.item.name)
                    {
                        int cur_count = Mathf.Max(isn.count, 0);
                        int space = inventory_slot_networked.MAX_STACK_SIZE - cur_count;
                        int want_add = right_click ? 1 : mi.count;
                        int add_amt = Mathf.Min(want_add, space);
                        if (add_amt <= 0) return; // Stack already at MAX_STACK_SIZE

                        // Server-confirmed atomic delete + recreate so concurrent pickup/add never dupes or loses items
                        item stack_item = isn.item;
                        int old_count = cur_count;
                        int new_total = cur_count + add_amt;
                        mark_slot_pending(slot_index);

                        isn.delete(() =>
                        {
                            clear_slot_pending(slot_index);
                            var new_slot = (inventory_slot_networked)client.create(
                                transform.position, "misc/networked_inventory_slot", this);

                            if (mi != null && mi.item != null && mi.item.name == stack_item.name && mi.count >= add_amt)
                            {
                                mi.count -= add_amt;
                                new_slot.set_item_count_index(stack_item, new_total, slot_index);
                            }
                            else
                            {
                                // Cursor changed/closed mid-flight -> restore original slot safely
                                new_slot.set_item_count_index(stack_item, old_count, slot_index);
                            }
                        });
                    }
                    else if (!right_click)
                    {
                        // Switch the mouse item with that in the slot (server-confirmed atomic delete)
                        if (slots[slot_index].accepts(mi.item))
                        {
                            item to_pickup = isn.item;
                            int quantity = isn.count;
                            if (to_pickup == null || quantity <= 0) return;

                            mark_slot_pending(slot_index);
                            isn.delete(() =>
                            {
                                clear_slot_pending(slot_index);
                                if (mi != null && mi.item != null && mi.count > 0 && slots[slot_index].accepts(mi.item))
                                {
                                    item put_item = mi.item;
                                    int put_count = mi.count;
                                    mi.count = 0;

                                    var new_slot = (inventory_slot_networked)client.create(
                                        transform.position, "misc/networked_inventory_slot", this);
                                    new_slot.set_item_count_index(put_item, put_count, slot_index);
                                    mouse_item.create(to_pickup, quantity, this);
                                }
                                else
                                {
                                    // Cursor closed mid-flight -> restore original slot safely
                                    add(to_pickup, quantity, popup_if_player: false);
                                }
                            });
                        }
                    }

                    return;
                }
                else
                {
                    if (isn.item == null || isn.count <= 0) return;

                    // Move the contents of the slot directly into the player inventory
                    // (or from the player inventory to the interacting inventory)
                    if (controls.held(controls.BIND.QUICK_ITEM_TRANSFER))
                    {
                        // Copies for lambda function
                        item transfer_item = isn.item;
                        int transfer_count = isn.count;

                        // Transfer into player inventory, or out of player inventory
                        inventory target = player.current.inventory;
                        if (this == player.current.inventory)
                        {
                            // Transfer out of player inventory, prioritising
                            // left_menu inventory, then the player crafting menu.
                            target = player.current.interactions?.editable_inventory();
                            if (target == null) target = player.current.crafting_menu;
                        }

                        if (target != null && target.can_add(transfer_item, transfer_count))
                        {
                            mark_slot_pending(slot_index);
                            isn.delete(() =>
                            {
                                clear_slot_pending(slot_index);
                                // Transfer into target inventory
                                target.add(transfer_item, transfer_count, popup_if_player: false);
                            });
                        }

                        return;
                    }

                    // Server-confirmed atomic pickup from the slot
                    mark_slot_pending(slot_index);
                    isn.pickup(right_click, () => clear_slot_pending(slot_index));
                    return;
                }
            }

        // If we've got here => the slot is not yet networked => it's empty
        if (mi != null && mi.item != null && mi.count > 0 && slots[slot_index].accepts(mi.item))
        {
            // We're putting the item(s) in this slot
            // Create a networked slot with the corresponding info
            var isn = (inventory_slot_networked)client.create(
                transform.position, "misc/networked_inventory_slot", this);
            if (right_click)
            {
                isn.set_item_count_index(mi.item, 1, slot_index);
                mi.count--;
            }
            else
            {
                isn.set_item_count_index(mi.item, mi.count, slot_index);
                mi.count = 0;
            }
        }
    }

    public bool can_add(string item, int count)
    {
        var to_add = Resources.Load<item>("items/" + item);
        if (to_add == null) throw new System.Exception("Could not find the item " + item);
        return can_add(to_add, count);
    }

    public bool can_add(item item, int count)
    {
        if (item == null || count <= 0)
            return true;

        // Ensure we're adding the prefab version of this item
        item = Resources.Load<item>("items/" + item.name);

        // Sum remaining stack capacity without overflowing MAX_STACK_SIZE
        long capacity = 0;
        var networked_indicies = new HashSet<int>();
        foreach (var isn in networked_slots)
        {
            if (isn == null || isn.is_pending_delete) continue;
            if (isn.item_name == item.name)
            {
                capacity += (long)inventory_slot_networked.MAX_STACK_SIZE - Mathf.Max(isn.count, 0);
                if (capacity >= count) return true;
            }
            networked_indicies.Add(isn.index);
        }

        // See if there are free slots to hold the remaining items
        for (int i = 0; i < slots.Length; ++i)
        {
            if (networked_indicies.Contains(i)) continue; // This slot is taken
            if (slots[i].accepts(item))
            {
                capacity += inventory_slot_networked.MAX_STACK_SIZE;
                if (capacity >= count) return true;
            }
        }

        return false;
    }

    public bool add(string item, int count)
    {
        var to_add = Resources.Load<item>("items/" + item);
        if (to_add == null) throw new System.Exception("Could not find the item " + item);
        return add(to_add, count);
    }

    public bool add(item item, int count) => add(item, count, popup_if_player: true);

    public bool add(item item, int count, bool popup_if_player = true)
    {
        if (item == null || count <= 0)
            return true;

        // Ensure we're adding the prefab version of this item
        item = Resources.Load<item>("items/" + item.name);

        if (!can_add(item, count))
            return false;

        int remaining = count;

        // Fill existing matching slots up to MAX_STACK_SIZE without overflowing
        var networked_indicies = new HashSet<int>();
        foreach (var isn in networked_slots)
        {
            if (isn == null || isn.is_pending_delete) continue;
            networked_indicies.Add(isn.index);
            if (remaining > 0)
                remaining -= isn.add_clamped(item, remaining);
        }

        // Spill any remainder into empty accepting slots
        if (remaining > 0)
        {
            for (int i = 0; i < slots.Length && remaining > 0; ++i)
            {
                if (networked_indicies.Contains(i)) continue; // This slot is taken
                if (slots[i].accepts(item))
                {
                    int chunk = Mathf.Min(remaining, inventory_slot_networked.MAX_STACK_SIZE);
                    var isn = (inventory_slot_networked)client.create(
                        transform.position, "misc/networked_inventory_slot", this);
                    isn.set_item_count_index(item, chunk, i);
                    remaining -= chunk;
                }
            }
        }

        int actually_added = count - remaining;
        bool added = actually_added > 0;

        // If this is the local player inventory, display a message on success
        if (popup_if_player && added && GetComponentInParent<player>() == player.current)
        {
            int total = 0;
            contents().TryGetValue(item, out total);
            string msg = "+ " + actually_added.qs() + " " +
                         (actually_added > 1 ? item.plural : item.display_name) +
                         " (" + total + ")";
            popup_message.create(msg);
        }

        return remaining == 0;
    }

    public bool remove(string item, int count)
    {
        var to_remove = Resources.Load<item>("items/" + item);
        if (to_remove == null) throw new System.Exception("Could not find the item " + item);
        return remove(to_remove, count);
    }

    public bool remove(item item, int count)
    {
        // Tried to remove nothing, always succeeds
        if (item == null || count == 0)
            return true;

        // Ensure we're removing the prefab version of the item
        // and that we have enough of the item to remove
        item = Resources.Load<item>("items/" + item.name);
        if (!contains(item.name, count)) return false;

        // Run over the occupied (networked) slots, and remove count items
        foreach (var isn in new List<inventory_slot_networked>(networked_slots))
        {
            count -= isn.remove(item, count);
            if (count <= 0) break;
        }

        if (count != 0)
            throw new System.Exception("Items not removed properly!");

        // Removal successful
        return true;
    }

    public bool contains(string item, int count = 1)
    {
        var to_test = Resources.Load<item>("items/" + item);
        if (to_test == null) throw new System.Exception("Could not find the item " + item);
        return item_collection_extensions.contains(this, to_test, count);
    }

    public inventory_slot_networked find_slot_by_item(item item)
    {
        if (item == null) return null;
        foreach (var isn in networked_slots)
            if (isn.item_name == item.name)
                return isn;
        return null;
    }

    public bool empty
    {
        get
        {
            foreach (var isn in networked_slots)
                if (isn.item != null && isn.count > 0)
                    return false;
            return true;
        }
    }

    public Dictionary<item, int> contents()
    {
        Dictionary<item, int> ret = new Dictionary<item, int>();
        foreach (var isn in networked_slots)
        {
            if (isn == null || isn.is_pending_delete) continue; // Destroyed or deleting
            if (isn.item == null) continue; // No item
            if (isn.count < 1) continue; // No quantity

            // Add the contents to the dictionary without overflowing int.MaxValue
            if (!ret.ContainsKey(isn.item)) ret[isn.item] = isn.count;
            else
            {
                long sum = (long)ret[isn.item] + isn.count;
                ret[isn.item] = sum > int.MaxValue ? int.MaxValue : (int)sum;
            }
        }
        return ret;
    }

    public int count(string item)
    {
        return item_collection_extensions.count(this,
            Resources.Load<item>("items/" + item));
    }

    struct change_listener_info
    {
        public remove_func remove_func;
        public on_change_func callback;
    }

    public delegate void on_change_func();
    public delegate bool remove_func();

    HashSet<change_listener_info> listeners = new HashSet<change_listener_info>();
    public void add_on_change_listener(on_change_func f, remove_func remove_listener_delegate = null)
    {
        listeners.Add(new change_listener_info
        {
            remove_func = remove_listener_delegate,
            callback = f
        });
    }

    /// <summary> Call to invoke listeners added via <see cref="add_on_change_listener(on_change_func)"/>. </summary>
    public void invoke_on_change()
    {
        foreach (var f in new List<change_listener_info>(listeners))
        {
            if (f.remove_func != null && f.remove_func())
            {
                listeners.Remove(f);
                continue;
            }

            f.callback?.Invoke();
        }
    }

    public int last_frame_changed { get; private set; }

    /// <summary> Called when an <see cref="inventory_slot_networked"/> changes contents. </summary>
    public void on_slot_change(int slot_index, item item, int count)
    {
        clear_slot_pending(slot_index);
        slots[slot_index].update(item, count, this);
        last_frame_changed = Time.frameCount;
        invoke_on_change();

        // If two clients simultaneously placed into the same empty slot, reconcile the duplicate
        // on the authoritative client by merging/relocating the extra networked slot cleanly.
        if (has_authority && count > 0)
            reconcile_duplicate_slot(slot_index);
    }

    void reconcile_duplicate_slot(int slot_index)
    {
        inventory_slot_networked keeper = null;
        inventory_slot_networked duplicate = null;
        foreach (var isn in networked_slots)
        {
            if (isn == null || isn.is_pending_delete || isn.index != slot_index) continue;
            if (isn.network_id <= 0) continue; // Wait until registered
            if (keeper == null)
            {
                keeper = isn;
            }
            else if (isn.network_id < keeper.network_id)
            {
                duplicate = keeper;
                keeper = isn;
            }
            else
            {
                duplicate = isn;
            }
        }

        if (duplicate != null && duplicate.item != null && duplicate.count > 0)
        {
            item dup_item = duplicate.item;
            int dup_count = duplicate.count;
            duplicate.delete(() => add(dup_item, dup_count, popup_if_player: false));
        }
    }
}
