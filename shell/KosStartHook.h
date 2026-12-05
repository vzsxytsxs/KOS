#pragma once
#include <string>
#include <winrt/Windows.UI.Xaml.h>

/// KosStartHook.cpp: the Tap's named elements, for the taskbar's Start button.
void KosStartElement(const std::wstring& name, const std::wstring& type, const winrt::Windows::UI::Xaml::FrameworkElement& element);
