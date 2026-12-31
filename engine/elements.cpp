// Finds out what is under the mouse, in the words Windows itself uses for screen readers.
#include "engine.h"
#include <cmath>
#include <uiautomation.h>
#include <wrl/client.h>
using Microsoft::WRL::ComPtr;

static IUIAutomation* automation() {
  // One per thread, because COM objects belong to the thread that made them.
  thread_local ComPtr<IUIAutomation> it;
  if (!it) {
    CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    if (FAILED(CoCreateInstance(CLSID_CUIAutomation8, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&it)))) CoCreateInstance(CLSID_CUIAutomation, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&it));
    ComPtr<IUIAutomation2> two;
    if (it && SUCCEEDED(it.As(&two))) { two->put_ConnectionTimeout(1500); two->put_TransactionTimeout(2500); }
  }
  return it.Get();
}

static void take(BSTR text, wchar_t* to, int capacity) {
  int n = 0;
  for (const wchar_t* c = text; c && *c && n < capacity - 1; c++) to[n++] = *c < 32 ? L' ' : *c;
  to[n] = 0;
  SysFreeString(text);
}

// Things a person means when they click, as opposed to the text or picture inside them.
static bool meaningful(CONTROLTYPEID t) {
  switch (t) {
    case UIA_ButtonControlTypeId: case UIA_ListItemControlTypeId: case UIA_TreeItemControlTypeId: case UIA_MenuItemControlTypeId: case UIA_TabItemControlTypeId:
    case UIA_HyperlinkControlTypeId: case UIA_CheckBoxControlTypeId: case UIA_RadioButtonControlTypeId: case UIA_EditControlTypeId: case UIA_ComboBoxControlTypeId:
    case UIA_SplitButtonControlTypeId: case UIA_DataItemControlTypeId: case UIA_SliderControlTypeId: case UIA_HeaderItemControlTypeId: return true;
  }
  return false;
}

static void fill(IUIAutomationElement* el, ElementInfo* info) {
  *info = {};
  BSTR s = nullptr; BOOL b = FALSE; RECT r = {};
  if (SUCCEEDED(el->get_CurrentName(&s))) take(s, info->name, 260); s = nullptr;
  if (SUCCEEDED(el->get_CurrentAutomationId(&s))) take(s, info->automationId, 128); s = nullptr;
  if (SUCCEEDED(el->get_CurrentClassName(&s))) take(s, info->className, 128); s = nullptr;
  el->get_CurrentControlType(&info->controlType);
  if (SUCCEEDED(el->get_CurrentIsPassword(&b))) info->isPassword = b;
  if (SUCCEEDED(el->get_CurrentBoundingRectangle(&r))) { info->left = r.left; info->top = r.top; info->right = r.right; info->bottom = r.bottom; }
  ComPtr<IUIAutomationTreeWalker> walker; ComPtr<IUIAutomationElement> parent;
  if (SUCCEEDED(automation()->get_ControlViewWalker(&walker)) && SUCCEEDED(walker->GetParentElement(el, &parent)) && parent && SUCCEEDED(parent->get_CurrentName(&s))) take(s, info->parentName, 128);
}

static ComPtr<IUIAutomationElement> climb(ComPtr<IUIAutomationElement> el) {
  ComPtr<IUIAutomationTreeWalker> walker; automation()->get_ControlViewWalker(&walker);
  ComPtr<IUIAutomationElement> at = el;
  for (int i = 0; i < 5 && at; i++) {
    CONTROLTYPEID t = 0; at->get_CurrentControlType(&t);
    if (meaningful(t)) return at;
    if (t == UIA_WindowControlTypeId || t == UIA_PaneControlTypeId || t == UIA_DocumentControlTypeId) break;
    ComPtr<IUIAutomationElement> up; walker->GetParentElement(at.Get(), &up); at = up;
  }
  return el;
}

LANORA int __stdcall LanoraElementAt(int x, int y, ElementInfo* info) {
  auto a = automation(); if (!a) return 0;
  ComPtr<IUIAutomationElement> el;
  if (FAILED(a->ElementFromPoint({x, y}, &el)) || !el) return 0;
  fill(climb(el).Get(), info);
  info->window = (int64_t)GetAncestor(WindowFromPoint({x, y}), GA_ROOT);
  return 1;
}

LANORA int __stdcall LanoraFocusedElement(ElementInfo* info) {
  auto a = automation(); if (!a) return 0;
  ComPtr<IUIAutomationElement> el;
  if (FAILED(a->GetFocusedElement(&el)) || !el) return 0;
  fill(el.Get(), info);
  info->window = (int64_t)GetForegroundWindow();
  return 1;
}

static ComPtr<IUIAutomationCondition> both(IUIAutomationCondition* x, IUIAutomationCondition* y) { ComPtr<IUIAutomationCondition> c; automation()->CreateAndCondition(x, y, &c); return c; }
static ComPtr<IUIAutomationCondition> is(PROPERTYID id, const wchar_t* text) {
  VARIANT v; v.vt = VT_BSTR; v.bstrVal = SysAllocString(text); ComPtr<IUIAutomationCondition> c;
  automation()->CreatePropertyCondition(id, v, &c); VariantClear(&v); return c;
}
static ComPtr<IUIAutomationCondition> is(PROPERTYID id, int number) {
  VARIANT v; v.vt = VT_I4; v.lVal = number; ComPtr<IUIAutomationCondition> c; automation()->CreatePropertyCondition(id, v, &c); return c;
}

// Looks for the same thing again: by its name and kind first, then its inner id.
// When several match, the one with the same parent and the closest place wins.
LANORA int __stdcall LanoraFindElement(int64_t window, const ElementInfo* want, double relX, double relY, ElementInfo* found) {
  auto a = automation(); if (!a) return 0;
  ComPtr<IUIAutomationElement> root;
  if (FAILED(a->ElementFromHandle((UIA_HWND)window, &root)) || !root) return 0;
  RECT wr; GetWindowRect((HWND)window, &wr);
  double px = wr.left + relX * (wr.right - wr.left), py = wr.top + relY * (wr.bottom - wr.top);
  auto kind = is(UIA_ControlTypePropertyId, want->controlType);
  ComPtr<IUIAutomationCondition> tries[2];
  if (*want->name) tries[0] = both(kind.Get(), is(UIA_NamePropertyId, want->name).Get());
  // Inner ids that are only numbers are list positions, which change.
  bool steady = *want->automationId && !iswdigit(want->automationId[0]);
  if (steady && (!*want->name || want->controlType == UIA_EditControlTypeId || want->controlType == UIA_ComboBoxControlTypeId)) tries[1] = both(kind.Get(), is(UIA_AutomationIdPropertyId, want->automationId).Get());
  for (auto& condition : tries) {
    if (!condition) continue;
    ComPtr<IUIAutomationElementArray> all; int count = 0;
    if (FAILED(root->FindAll(TreeScope_Descendants, condition.Get(), &all)) || !all) continue;
    all->get_Length(&count);
    double best = 1e18; int usable = 0; ElementInfo winner = {};
    for (int i = 0; i < count && i < 60; i++) {
      ComPtr<IUIAutomationElement> el; ElementInfo info; BOOL off = FALSE;
      if (FAILED(all->GetElement(i, &el))) continue;
      el->get_CurrentIsOffscreen(&off); fill(el.Get(), &info);
      if (info.right <= info.left || info.bottom <= info.top) continue;
      usable++;
      double score = hypot((info.left + info.right) / 2.0 - px, (info.top + info.bottom) / 2.0 - py);
      if (off) score += 1e6;
      if (wcscmp(info.parentName, want->parentName)) score += 5e4;
      if (wcscmp(info.className, want->className)) score += 2e4;
      if (score < best) {
        best = score;
        if (off) { ComPtr<IUIAutomationScrollItemPattern> scroll; if (SUCCEEDED(el->GetCurrentPatternAs(UIA_ScrollItemPatternId, IID_PPV_ARGS(&scroll))) && scroll) { scroll->ScrollIntoView(); Sleep(150); fill(el.Get(), &info); } }
        winner = info;
      }
    }
    if (usable) { *found = winner; found->window = window; found->matches = usable; return 1; }
  }
  return 0;
}

// Reads what is written in a box, such as a browser's address bar.
LANORA int __stdcall LanoraElementValue(int64_t window, const wchar_t* name, int controlType, wchar_t* value, int capacity) {
  auto a = automation(); if (!a) return 0;
  ComPtr<IUIAutomationElement> root, el;
  if (FAILED(a->ElementFromHandle((UIA_HWND)window, &root)) || !root) return 0;
  auto condition = is(UIA_ControlTypePropertyId, controlType);
  if (name && *name) condition = both(condition.Get(), is(UIA_NamePropertyId, name).Get());
  if (FAILED(root->FindFirst(TreeScope_Descendants, condition.Get(), &el)) || !el) return 0;
  ComPtr<IUIAutomationValuePattern> pattern; BSTR text = nullptr;
  if (FAILED(el->GetCurrentPatternAs(UIA_ValuePatternId, IID_PPV_ARGS(&pattern))) || !pattern || FAILED(pattern->get_CurrentValue(&text))) return 0;
  take(text, value, capacity);
  return 1;
}
