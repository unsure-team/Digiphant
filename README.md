# Digiphant

- **Team:** Unsure
- **Members:** Zai Chen, Yixin Deng, Hui Liu
- **Demo video:** [Open the demo video folder on Google Drive](https://drive.google.com/drive/folders/1qAcGVPCauhHg67ZFzneLxmXj0plssQsz?usp=drive_link)
- **Performance scene:** [`Assets/StudentWork/Scenes/Meadow Summer.unity`](Assets/StudentWork/Scenes/Meadow%20Summer.unity)
- **Setup:** [Installation and controls](DIGIPHANT_SETUP.md)

## Group Reflection

### Tested improvement

The supplied files included basic animations and controls, but did not handle transitions between actions. During testing, we noticed foot sliding and abrupt animation changes. We used an **action state machine** to manage walking, running, eating, drinking, and sleeping, added **animation blending** to smooth the transitions, and matched animation playback speed to actual movement speed.

When testing movement in the environment, we also found that the elephant could get stuck against trees or rocks. We modified the **collision handling** so it could slide along obstacle surfaces and use **assisted steering** to move around obstacles ahead. For cases where it still got stuck, we added **automatic stuck recovery**: when the system keeps receiving a forward command but the elephant barely moves, it checks nearby directions, helps the elephant turn and move toward an open route, and then returns control to the players.

The **follow camera** could also be blocked by trees or pushed inside the elephant by colliders. We added **occlusion fading** so entire trees or objects blocking the elephant become temporarily see-through and return to normal once they no longer obstruct the view. The camera also adjusts its height near walls to avoid entering the model.

### Remaining limitation

**Multi-person pose detection** remained unstable. We made improvements before the demo, and the system worked well during testing. However, during the live demo, it still frequently failed to detect all three players' **body landmarks** at the same time. We suspect that clothing and the background may have contributed to this. Although we divided the camera view into three sections, one for each player, we still had to repeatedly adjust our positions before everyone could be detected. This made setup time-consuming and affected the reliability of group control.
