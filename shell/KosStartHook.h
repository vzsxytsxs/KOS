#pragma once
#include <string>
#include <winrt/Windows.UI.Xaml.h>

/// KosStartHook.cpp: the Tap's named elements, for the taskbar's Start button.
void KosStartElement(const std::wstring& name, const std::wstring& type, const winrt::Windows::UI::Xaml::FrameworkElement& element);

/// KosStartHook.cpp: a taskbar app's button (Taskbar.TaskListButton), for its right click (KOS Start's own menu).
void KosStartAppButton(const winrt::Windows::UI::Xaml::FrameworkElement& element);

/// KosStartHook.cpp: on a Win32 (Windows 10-style) taskbar, the Start button's press, from a message hook on the calling thread (the
/// taskbar's). False when the hook couldn't be set.
bool KosStartClassic();
