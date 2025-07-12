# vsmechanica

# Description

This is a mod for the game Vintage story.
The goal of this mod is to add features to the mechanical power system. This includes:

- New mechanics
- New blocks/items
- Performace improvements

# Features
- Replaces the mechanical power network solver with one that considers inertia, momentum, and conservation of energy.
- Adds a flywheel capable of storing kinetic energy.
- Networks without a power source will stay moving.

# Roadmap

In no particular order, and mainly depends on my whims of what to work on and free time.

- Performance and bug fixes.
  - Removing static networks without a power source or energy.
  - Adaptive stepping of the solver. (Stable, unchanging networks don't need as much computing as fast changing ones)
  - Weird bug causing networks to appear frozen when destroying part of them.
  - Weird bug that causes networks without nodes to stick around and not be deleted on client.
  - Fixing collision for the flywheel.
- Inspection of network power, energy, and speed.
  - Perhaps some kind of meter or item for survival?
- Belt that can transmit power.
- Potential energy storage.
- Speed limit for devices
  - Going above the max speed will cause fire or device breaking.
- Torque limit for devices
  - Going above the max will cause device breaking.
- Governor (speed regulator)
- Torque regulator
- Torque limiter