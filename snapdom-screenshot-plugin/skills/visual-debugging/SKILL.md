# Visual Debugging with SnapDOM Screenshot

## When to use
Use `capture_screenshot` whenever the user reports visual, layout, alignment, overflow, clipping, or theme issues and inspecting source code alone is not enough.

## Best practices
1. **Capture before fixing**: Take one baseline screenshot of the affected region (prefer a specific CSS selector over the entire page when diagnosing a single component).
2. **Keep width reasonable**: Default `1280` CSS px is ideal for full views; use `640`–`960` for narrow sidebars or dialogs to save multimodal tokens.
3. **Verify after editing**: After applying CSS/template fixes, capture the same selector again and compare visually before concluding.
4. **Never screenshot sensitive data**: Avoid capturing views containing raw API keys or credentials unless explicitly requested by the user.
