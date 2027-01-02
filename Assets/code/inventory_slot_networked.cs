using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary> The in-game (rather than ui), networked component of an inventory slot. </summary>
public class inventory_slot_networked : networked
{
    public const int MAX_STACK_SIZE = int.MaxValue;

    // Public getters
    public inventory inventory => GetComponentInParent<inventory>();
    public item item => Resources.Load<item>("items/" + item_name);
    public string item_name => contents.first;
    public int count => contents.second;
    public int index => net_index.value;
    public bool is_pending_delete => !gameObject.activeSelf;

    // The actual contents of this slot are networked
    networked_variables.net_int net_index; // The inventory slot coordinate
    networked_variables.simple_networked_pair<string, int> contents; // The actual contents of the slot

    public override void on_init_network_variables()
    {
        net_index = new networked_variables.net_int(default_value: -1);

        contents = new networked_variables.simple_networked_pair<string, int>(
            new networked_variables.net_string(),
            new networked_variables.net_int());

        net_index.on_change_old_new = (old_value, new_value) =>
        {
            // Index value is not allowed to change (there is a 1:1 correspondance
            // between indexed inventory slots and their networked version). However,
            // if the old value is < 0, then this is the first time we're assigning
            // this correspondance, which is obviously allowed and triggers an
            // inventory.on_slot_change.
            if (old_value >= 0 && (old_value != new_value))
                throw new System.Exception("Tried to overwrite slot index!");

            // Only trigger an on_slot_change when the index is first 
            // assigned and my contents are not empty; this happens
            // if the contents are deserialized before the index 
            // (all other changes are handled by contents.on_change, which
            //  requires a valid index to already be set).
            if (old_value <= 0 && (item != null || count != 0))
                inventory.on_slot_change(index, item, count);
        };

        contents.on_change = () =>
        {
            if (net_index.value < 0) return; // Wait for correctly indexed slot
            inventory.on_slot_change(index, item, count);
        };
    }

    public override void on_forget(bool deleted)
    {
        base.on_forget(deleted);

        // We've been deleted => this is now an empty slot
        if (deleted) inventory.on_slot_change(index, null, 0);
    }

    public void set_item_count_index(item item, int count, int index)
    {
        if (count < 0) count = 0;
        net_index.value = index;
        contents.set(item == null || count == 0 ? "" : item.name, count);
    }

    public void switch_with(inventory_slot_networked other)
    {
        var tmp_item = item_name;
        var tmp_count = count;
        contents.set(other.item_name, other.count);
        other.contents.set(tmp_item, tmp_count);
    }

    /// <summary> Adds as much of <paramref name="count"/> as fits without overflowing
    /// <see cref="MAX_STACK_SIZE"/>. Returns the actual quantity added. </summary>
    public int add_clamped(item item, int count)
    {
        if (item == null || count <= 0 || is_pending_delete) return 0;
        if (item.name != item_name) return 0;
        int cur = Mathf.Max(this.count, 0);
        int space = MAX_STACK_SIZE - cur;
        if (space <= 0) return 0;
        int to_add = Mathf.Min(count, space);
        contents.second = cur + to_add;
        return to_add;
    }

    public bool add(item item, int count)
    {
        if (item == null || count <= 0 || is_pending_delete) return false;
        if (item.name == item_name && (long)Mathf.Max(this.count, 0) + count <= MAX_STACK_SIZE)
        {
            contents.second = Mathf.Max(this.count, 0) + count;
            return true;
        }
        return false;
    }

    /// <summary> Remove at most <paramref name="count"/> of the given
    /// item from the inventory. Returns the amount removed. </summary>
    public int remove(item item, int count)
    {
        if (item == null || count <= 0 || is_pending_delete) return 0;
        if (item.name == item_name)
        {
            int cur = Mathf.Max(this.count, 0);
            if (count >= cur)
            {
                // Remove all of the items in this slot
                // (by deleting the slot)
                contents.second = 0;
                delete();
                return cur;
            }
            else
            {
                // Remove count of the items from this slot
                contents.second = cur - count;
                return count;
            }
        }

        // Nothing has been removed
        return 0;
    }

    public void pickup(bool right_click, System.Action on_confirmed = null)
    {
        if (is_pending_delete || item == null || count <= 0) return;

        // Work out how much to pick up
        int cur_count = count;
        int to_pickup = right_click ? Mathf.Max(cur_count / 2, 1) : cur_count;
        if (to_pickup > cur_count) to_pickup = cur_count;

        // Snapshot state before server-confirmed atomic delete so at most ONE client
        // in multiplayer can claim this slot (prevents click-spam item duplication).
        item pickup_item = item;
        int remaining_count = cur_count - to_pickup;
        int slot_idx = index;
        inventory inv = inventory;

        delete(() =>
        {
            on_confirmed?.Invoke();

            if (remaining_count > 0 && inv != null)
            {
                var rem = (inventory_slot_networked)client.create(
                    inv.transform.position, "misc/networked_inventory_slot", inv);
                rem.set_item_count_index(pickup_item, remaining_count, slot_idx);
            }

            // Guard against a second mouse_item if player rapidly clicked another slot during latency
            var existing_mi = FindObjectOfType<mouse_item>();
            if (existing_mi != null)
            {
                if (existing_mi.item != null && existing_mi.item.name == pickup_item.name &&
                    (long)existing_mi.count + to_pickup <= MAX_STACK_SIZE)
                {
                    existing_mi.count += to_pickup;
                }
                else if (inv != null)
                {
                    inv.add(pickup_item, to_pickup, popup_if_player: false);
                }
            }
            else
            {
                mouse_item.create(pickup_item, to_pickup, inv);
            }
        });
    }

#if UNITY_EDITOR
    [UnityEditor.CustomEditor(typeof(inventory_slot_networked), true)]
    new class editor : networked.editor
    {
        public override void OnInspectorGUI()
        {
            base.OnInspectorGUI();
            if (!Application.isPlaying) return;
            var isn = (inventory_slot_networked)target;
            UnityEditor.EditorGUILayout.TextArea(
                "Item = " + isn.item_name + "\n" +
                "Count = " + isn.count + "\n" +
                "Slot = " + isn.index
            );
        }
    }
#endif
}