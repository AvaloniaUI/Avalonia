# Unloading Avalonia plugins

Run the host from the repository root:

```sh
dotnet run --project samples/UnloadableAssemblyLoadContext/UnloadableAssemblyLoadContext
```

The host builds the plugin and copies its output to a `Plugin` directory without referencing its assembly at compile time.
The plugin opens a window with styled, direct and inheritable attached properties, plus an override of a shared property's metadata.

## Verify unloading

1. Click inside the plugin window and drag its title bar.
2. In the host, click **Unload plugin**. This closes the plugin window, removes its application styles, unregisters its properties and invalidates its assembly asset caches.
3. Wait for **Plugin context collected**. This confirms that the collectible `AssemblyLoadContext` was reclaimed, not just that `Unload()` was called.
4. Click **Load plugin** and repeat, this time closing the plugin window yourself before clicking **Unload plugin**.

## Cleanup requirements

`UnregisterByModule` must receive the types from all assemblies in the plugin context.
It removes property owners and owned properties, including attached properties registered on surviving host types, and clears derived registration caches.
Properties owned by the host remain usable after plugin metadata is removed.
Plugins must also release their own external subscriptions, background work and any other host references before unloading.

## Windows UI Automation

Closing a window disconnects its root UI Automation (UIA) provider. A UIA client can also hold on to a focused control and its ancestors after a page is removed from a window that stays open.
Avalonia's Windows providers hold weak references to their automation peers, and parent peers discard invalidated child lists immediately. This allows removed controls to be collected without disconnecting the client from the rest of the window.
