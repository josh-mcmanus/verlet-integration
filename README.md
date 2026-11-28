# Verlet Rope Simulation

A 2D rope physics simulation built from scratch using Godot and C#.

I developed this as a standalone project to explore particle-based physics, constraint solving and collision handling without relying on existing implementations or Godot built-in physics functions.

I wanted to explore Verlet integration after learning about it and finding the approach particularly interesting. I also wanted to improve my understanding of the mathematics behind physics simulations and develop my programming skills by implementing the system myself.

## Example

![Rope movement](media/movement.gif)

![Rope collision](media/collision.gif)


## Controls

By default, one end of the rope follows the mouse, while the other mouse remains pinned and can by moved to the mouses current position by right click.

The pinning in one place at the end of the rope can be disabled by removing / commenting out Lines *77* and *95* of *Verlet.cs* .

Line 77: *PinSegment(_numRopeSegments - 1, new Vector2(500, 500));*

Line 95: *SetPinnedSegmentPosition(_numRopeSegments - 1, Input.IsMouseButtonPressed(MouseButton.Right) ? GetGlobalMousePosition() : _ropeSegments[_numRopeSegments - 1].PinnedPosition);*



## How It Works

The rope is represented by a series of particles connected by distance constraints. Each particle stores its current and previous positions, along with its pinned state. See struct *RopeSegment*.


### Verlet Integration
---
Particle movement is calculated using the difference between its currend and previous positions, with acceleration such as gravity applied to produce movement. This represents velocity without needing to store it separately for each particle.

Damping is also applied to the movement to simulate energy loss over time.

The main integration logic is implemented in *SimulateRope()*.


### Distance Constraints
---
After integration, distance constraints are applied between neighbouring particles to maintain the desired distance between rope particles.

The distance between two particles is calculated, any excess distance is corrected by moving the particles towards each other.

Constraints are solved iteratively, alternating the direction of traversal on each iteration to reduce directional bias.

This is handled by *ApplyConstraints()* and *CalculateConstraint()*.


### Pinned Segments
---
Individual particles can also be pinned to fixed positions and excluded from the normal simulation. This allows the rope to be anchored at specific points or attached to moving objects.

Pinned positions are updated separately, allowing them to follow objects such as a characters hand or a grapple hook without unpinning them.

Implemented in *PinSegment()*, *UnpinSegment()* and *SetPinnedSegmentPosition()*.


### Collision Shape Caching
---
Collision detection is implemented to prevent rope particles from passing through objects in the environment.

First, a bounding box is calculated around the rope, with additional padding to account for the ropes width and nearby objects.

This bounding box is used with Godot's *IntersectShape()* physics query to retrieve collision shapes that could potentially interact with the rope.

Information about each returned collision shape is then calculated and stored in a *CachedCollider* struct. This includes its shape type, transform and relevant dimensions, allowing collision calculations to reuse this information rather than repeatedly retrieving it.

The cache also stores an inverse transform for rectangles, allowing particles to be converted into the rectangles local space.

See the bounding box and collision query in *_PhysicsProcess()*, and the *CachedCollider* struct.


### Collision Handling
---
Each unpinned particle is checked against the cached collision shapes array. The collision calculation depends on their shape type.


#### Circles

The distance between the particle and the circles center is calculated. If this distance is smaller than the combined radii of the circle and the rope particle, then there has been a collision.

The particle is moved outwards along the collision normal until it is no longer overlapping.


#### Rectangles

The particles position is first transformed into the rectangles local space. This removes the rectangles world position and rotation from the calculation, making it much easier to check for a collision.

For example:
- Consider a rectangle centered at (100, 50) with dimensions of (30, 40), and a rope particle at (100, 50).

- Transforming the particle into the rectangle's local space changes its position to (10, 0), with the rectangle now centered at (0, 0) and its rotation removed.

- Since the rectangle extends (15, 20) in each direction, checking whether the particle is inside it becomes a simple comparison against those boundaries.

- The rectangle's dimensions are also expanded by the ropes collision radius, accounting for the rope's thickness.

- If an overlap is detecte, the amount of overlap is calculated on both axes. The particle is pushed out along the axis with the smallest overlap, resulting in the shortest correction needed to resolve the collision.

Finally, the correcte position is transformed back into world space.

Both collision implementations are handled in *SimulateCollision()*.


### Physics Stability
---
The simulation also uses substeps and multiple constraint iterations to improve stability.

Each physics update is divided into smaller substeps, with integration, constrain solving and collision resolution performed repeatedly. This helps prevent large movements between physics updates from causing excessive stretching or missed collision resolution.

The number of substeps and constraint iterations can be adjusted to balance simulation accuracy and performance.

Implemented in the physics loop within *_PhysicsProcess()*.


### Issues
---

Rectangle corner collisions:

- Collision detection currently checks individual rope particles against collision shapes, rather than checking the lines connecting neighbouring particles. This means that the rope can occasionally pass through the corner of a rectangle if the line between particles intersects the cornerm even when neither particle is inside the rectangle.

- One possible improvement would be to implement line-line intersection detection between the rope particles and rectangle edges, allowing collisions to be detected along the entire length of rope instead of only at individual particles.

Further reading:
- https://en.wikipedia.org/wiki/Line%E2%80%93line_intersection
- https://www.youtube.com/watch?v=fHOLQJo0FjQ


### More Information
---
- https://en.wikipedia.org/wiki/Verlet_integration
- https://toqoz.fyi/game-rope.html
- https://www.youtube.com/watch?v=bxG3XP4MVzk




## Running the Project

1. Clone the repository
2. Open the project using Godot 4 Mono, with .NET support 
3. Press run
