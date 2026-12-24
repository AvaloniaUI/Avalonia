#include "common.h"

static NSMenuItem* s_filePanelEditMenuItem;

static NSMenuItem* CreateFilePanelEditMenu()
{
    auto menu = [[NSMenu alloc] initWithTitle:@"Edit"];
    [menu addItemWithTitle:@"Undo" action:@selector(undo:) keyEquivalent:@"z"];
    auto redo = [menu addItemWithTitle:@"Redo" action:@selector(redo:) keyEquivalent:@"z"];
    redo.keyEquivalentModifierMask = NSEventModifierFlagCommand | NSEventModifierFlagShift;
    [menu addItem:[NSMenuItem separatorItem]];
    [menu addItemWithTitle:@"Cut" action:@selector(cut:) keyEquivalent:@"x"];
    [menu addItemWithTitle:@"Copy" action:@selector(copy:) keyEquivalent:@"c"];
    [menu addItemWithTitle:@"Paste" action:@selector(paste:) keyEquivalent:@"v"];
    [menu addItemWithTitle:@"Select All" action:@selector(selectAll:) keyEquivalent:@"a"];

    auto item = [[NSMenuItem alloc] initWithTitle:@"Edit" action:nil keyEquivalent:@""];
    item.submenu = menu;
    return item;
}

static void DetachFilePanelEditMenu()
{
    [s_filePanelEditMenuItem.menu removeItem:s_filePanelEditMenuItem];
}

static void AttachFilePanelEditMenu()
{
    auto mainMenu = [NSApp mainMenu];
    if (mainMenu == nil || s_filePanelEditMenuItem.menu != nil)
        return;

    if (s_filePanelEditMenuItem == nil)
        s_filePanelEditMenuItem = CreateFilePanelEditMenu();

    // Place the panel's shortcuts ahead of app-defined equivalents, after the application menu.
    [mainMenu insertItem:s_filePanelEditMenuItem atIndex:MIN(1, [mainMenu numberOfItems])];
}

extern dispatch_block_t ObservePanelFocusChangesForEditMenu(NSSavePanel* panel)
{
    auto center = [NSNotificationCenter defaultCenter];
    auto becameKey = [center addObserverForName:NSWindowDidBecomeKeyNotification object:panel queue:nil
                                    usingBlock:^(NSNotification*) { AttachFilePanelEditMenu(); }];
    auto resignedKey = [center addObserverForName:NSWindowDidResignKeyNotification object:panel queue:nil
                                      usingBlock:^(NSNotification*) { DetachFilePanelEditMenu(); }];

    return ^{
        [center removeObserver:becameKey];
        [center removeObserver:resignedKey];
        if (panel.isKeyWindow)
            DetachFilePanelEditMenu();
    };
}
