using System;
using Godot;

public partial class Verlet : Node2D
{
	// Rope
	private readonly int   _numRopeSegments = 100;			// Number of segments in the rope
	private readonly float _ropeSegmentLength = 10.0f;			// Length of each rope segment
	private readonly float _ropeDamping = 0.99f;			// Damping factor for the rope, to simulate energy loss over time. 1.0 = no damping, 0.0 = full damping
	private readonly float _ropeWidth = 5.0f;			// Width of the rope
	private readonly uint  _collisionMask = 1;				// Collision mask for the rope, to check for collisions with objects
	private readonly Color _ropeColor = Colors.Yellow;	// Color of the rope, when drawn
	
	private RopeSegment[] _ropeSegments;						// Array of rope segments, which are connected together to form the rope
	private Vector2 _ropeTargetPosition;						// Position of the first segment, set in physicsProcess. E.g. could be pinned to a character's hand, or the end of a grapple hook
	private Line2D rope;										// Line2D node used to draw the rope, which is a series of connected segments
	
	
	// Physics
	private readonly int     _numConstraintIterations = 8;		// Number of times per sub step, that the constraints are solved. More = more accurate, less = faster
	private readonly float 	 _collisionPadding = 20f;			// Padding around the bounding box, to catch nearby objects
	private readonly float 	 _collisionRadius = 5.0f;			// Radius of the circle used to check for collisions with objects
	private readonly int 	 _numSubSteps = 4;					// Number of times per delta, that the physics calculation runs. delta / _numSubSteps
	private readonly float	 _maxStepSpeed = 10f;				// Total distance a segment can move, in pixels per sub step
	
	private Vector2 _acceleration = new(0, 5000);				// Acceleration applied to the rope, currently only gravity, but could be wind, or other forces. E.g. (1000, 0) would be a wind to the right
	private PhysicsShapeQueryParameters2D _collisionQuery;		// Query used to check for collisions with objects, using a bounding box around the rope
	private Transform2D _queryTransform;						// Transform of the bounding box, used to check for collisions with objects
	
	
	// Bounding Box
	private CachedCollider[] _colliderCache = new CachedCollider[64];	// Cache collision objects, so they dont have to be recalculated
	private RectangleShape2D _ropeBoundsShape;							// Shape of bounding box used to check for collisions with objects
	private Rect2 _ropeBoundsRect;										// Used to make and draw the bounding box around the rope
	private int   _colliderCacheCount = 0;								// Number of collision objects in the cache, so it doesnt have to loop through the entire array every frame
	private readonly bool _drawBoundingBox = false;					 	// Draws a red bounding box around the rope, to show the area that is checked for collisions with objects
	
	
	
	
	public override void _Ready()
	{
		// Setup rope drawing properties
        rope = new Line2D
        {
            Width = _ropeWidth,
			DefaultColor = _ropeColor,
			BeginCapMode = Line2D.LineCapMode.Round,
			EndCapMode = Line2D.LineCapMode.Round,
			JointMode = Line2D.LineJointMode.Round,
			Antialiased = true,
        };
		
		// Setup collision query
		_collisionQuery = new PhysicsShapeQueryParameters2D
		{
			CollideWithAreas = true,
			CollideWithBodies = true,
			CollisionMask = _collisionMask,
		};
		
		
		// Setup rope
		_ropeTargetPosition = GetGlobalMousePosition();
		Vector2 startingPosition = _ropeTargetPosition;
		
		// Add segments
		_ropeSegments = new RopeSegment[_numRopeSegments];
		
		for (int i = 0; i < _numRopeSegments; i++)
		{
			_ropeSegments[i] = new RopeSegment(startingPosition);
			startingPosition.Y += _ropeSegmentLength;
		}
		
		// Pin segments
		PinSegment(0, _ropeTargetPosition);
		PinSegment(_numRopeSegments - 1, new Vector2(500, 500));
		
		// Add rope to scene
		AddChild(rope);
    }
	
	
	public override void _PhysicsProcess(double delta)
	{
		if (_drawBoundingBox)
		{
			QueueRedraw();
		}
		
		
		// Set pinned segment positions
		// First segment follows mouse position, last segment is pinned to the mouse position with right click
		SetPinnedSegmentPosition(0, GetGlobalMousePosition());
		SetPinnedSegmentPosition(_numRopeSegments - 1, Input.IsMouseButtonPressed(MouseButton.Right) ? GetGlobalMousePosition() : _ropeSegments[_numRopeSegments - 1].PinnedPosition);
		
		// E.g. Attached to characters hand
		// SetPinnedSegmentPosition(0, hand.GlobalPosition);
		// E.g. End of rope follows grapple hook
		// SetPinnedSegmentPosition(_numRopeSegments - 1, grappleHook.GlobalPosition);
		
		
		
		// Collision
		var stateSpace = GetWorld2D().DirectSpaceState;
		_colliderCacheCount = 0;
		
		
		// Create bounding box around rope, to check for nearby collision objects
		Vector2 min = _ropeSegments[0].CurrentPosition;
		Vector2 max = _ropeSegments[0].CurrentPosition;
		
		foreach (RopeSegment segment in _ropeSegments)
		{
			if (segment.CurrentPosition.X < min.X) min.X = segment.CurrentPosition.X;
			if (segment.CurrentPosition.X > max.X) max.X = segment.CurrentPosition.X;
			
			if (segment.CurrentPosition.Y < min.Y) min.Y = segment.CurrentPosition.Y;
			if (segment.CurrentPosition.Y > max.Y) max.Y = segment.CurrentPosition.Y;
		}
		
		// Add padding, so nearby objects are caught
		float padding = _ropeWidth + _collisionPadding;
		min -= new Vector2(padding, padding);
		max += new Vector2(padding, padding);
		
		
		// Setup collision query
		_ropeBoundsRect  = new Rect2() { Size = max - min, Position = min};
		_ropeBoundsShape = new RectangleShape2D() { Size = _ropeBoundsRect.Size };
		_queryTransform  = new Transform2D(0, _ropeBoundsRect.GetCenter());
		
		_collisionQuery.Shape = _ropeBoundsShape;
		_collisionQuery.Transform = _queryTransform;
		
		// Get all collision objects within the bounding box
		var results = stateSpace.IntersectShape(_collisionQuery);
		
		
		// Calculate and cache collision data
		foreach (var hit in results)
		{
			// Prevent out of bounds exception if there are more collision objects than the array can hold
			if (_colliderCacheCount >= _colliderCache.Length) break;
			
			var colliderObj = hit["collider"].As<CollisionObject2D>();
			int  shapeIndex = hit["shape"].AsInt32();
			uint shapeOwner = colliderObj.ShapeFindOwner(shapeIndex);
			
			// Global transform of object with its parents transform applied (if parent is at (100, 200) then the child is also affected by that)
			Transform2D globalXform = colliderObj.GlobalTransform * colliderObj.ShapeOwnerGetTransform(shapeOwner);
			Shape2D shape = colliderObj.ShapeOwnerGetShape(shapeOwner, shapeIndex);
			
			
			_colliderCache[_colliderCacheCount] = new CachedCollider();
			
			// Cache collision shapes
			if (shape is CircleShape2D circle)
			{
                _colliderCache[_colliderCacheCount] = new CachedCollider
                {
                    Type = ColliderType.Circle,
					Transform = globalXform,
                    Radius = circle.Radius * globalXform.Scale.X
                };
				
				_colliderCacheCount++;
            }
			else if (shape is RectangleShape2D rect)
			{
				_colliderCache[_colliderCacheCount] = new CachedCollider
				{
					Type = ColliderType.Box,
					Transform = globalXform,
					InverseTransform = globalXform.AffineInverse(),
					HalfExtents = rect.Size * 0.5f
				};
				
				_colliderCacheCount++;
			}
		}
		
		
		
		// Run physics
		float subDelta = (float)delta / _numSubSteps;
		float subDeltaSqr = subDelta * subDelta;
		float subDamping = Mathf.Pow(_ropeDamping, 1f / _numSubSteps);
		
		for (int x = 0; x < _numSubSteps; x++)
		{
			SimulateRope(subDeltaSqr, subDamping);
			
			for (int y = 0; y < _numConstraintIterations; y++)
			{
				ApplyConstraints(y % 2 == 1); // Alternate direction of constraint solving each iteration, to prevent bias in one direction
				SimulateCollision();
			}
		}
		
		DrawRope();
	}
	
	
	
	
	// Simulates the rope by applying acceleration and damping to each segment, and moving them based on their previous position.
	private void SimulateRope(float subDeltaSqr, float damping)
	{
		Vector2 accelerationStep = _acceleration * subDeltaSqr;
		float   maxSpeedSqr = _maxStepSpeed * _maxStepSpeed;
		
		for (int i = 0; i < _numRopeSegments; i++)
		{
			ref RopeSegment segment = ref _ropeSegments[i];
			
			if (segment.isPinned)
			{
				continue;
			}
			
			Vector2 velocity = (segment.CurrentPosition - segment.PreviousPosition) * damping;
			
			// Limit speed
			float speedSqr = velocity.LengthSquared();
			if (speedSqr > maxSpeedSqr)
			{
				velocity *= _maxStepSpeed / Mathf.Sqrt(speedSqr);
			}
			
			Vector2 newPosition = segment.CurrentPosition + velocity + accelerationStep;
			
			segment.PreviousPosition = segment.CurrentPosition;
			segment.CurrentPosition  = newPosition;
		}
	}
	
	
	
	// Applies the constraint algorithm to the rope segments, to keep them at a fixed distance from each other.
	private void ApplyConstraints(bool reverse)
	{
		// Pin segments to their pinned positions
		for (int i = 0; i < _numRopeSegments; i++)
		{
			ref RopeSegment segment = ref _ropeSegments[i];
			if (segment.isPinned)
			{
				segment.CurrentPosition  = segment.PinnedPosition;
				segment.PreviousPosition = segment.PinnedPosition;
			}
		}
		
		// Alternate direction of constraint solving each iteration, to prevent bias in one direction
		if (!reverse)
		{
			for (int i = 1; i < _numRopeSegments; i++)
			{
				CalculateConstraint(i);
			}
		}
		else
		{
			for (int i = _numRopeSegments - 1; i >= 1; i--)
			{
				CalculateConstraint(i);
			}
		}
	}
	
	
	// Calculates the constraint between two rope segments, and moves them to maintain the correct distance between them.
	private void CalculateConstraint(int i)
	{
		ref RopeSegment currentSegment  = ref _ropeSegments[i];
		ref RopeSegment previousSegment = ref _ropeSegments[i - 1];
		
		Vector2 difference = currentSegment.CurrentPosition - previousSegment.CurrentPosition;
		float distance = difference.Length();
		
		//Prevent rope from stretching, and division by zero error
		if (distance <= _ropeSegmentLength || distance == 0)
		{
			return;
		}
		
		Vector2 direction = difference / distance;
		
		float error = distance - _ropeSegmentLength;
		Vector2 correction = error * direction;
		
		// Apply correction to unpinned segments
		if (currentSegment.isPinned && previousSegment.isPinned)
		{
			return;
		}
		else if (currentSegment.isPinned)
		{
			previousSegment.CurrentPosition += correction;
		}
		else if (previousSegment.isPinned)
		{
			currentSegment.CurrentPosition -= correction;
		}
		else
		{
			currentSegment.CurrentPosition  -= correction * 0.5f;
			previousSegment.CurrentPosition += correction * 0.5f;
		}
	}
	
	
	
	// Checks if any rope segments are colliding with any collision objects, and moves the segments out of the collision.
	private void SimulateCollision()
	{
		for (int x = 0; x < _ropeSegments.Length; x++)
		{
			ref RopeSegment segment = ref _ropeSegments[x];
			
			if (segment.isPinned)
			{
				continue;
			}
			
			for (int y = 0; y < _colliderCacheCount; y++)
			{
				CachedCollider collider = _colliderCache[y];
				
				if (collider.Type == ColliderType.Circle)
				{
					Vector2 diff = segment.CurrentPosition - collider.Transform.Origin;
					float minDist = collider.Radius + _ropeWidth;
					float distSqr = diff.LengthSquared();

					if (distSqr < (minDist * minDist) && distSqr > 0.00001f)
					{
						float dist = Mathf.Sqrt(distSqr);
						Vector2 normal = diff / dist;
						segment.CurrentPosition = collider.Transform.Origin + normal * minDist;
					}
				}
				else if (collider.Type == ColliderType.Box)
				{
					// Convert segment position relative to box
					Vector2 localPos = collider.InverseTransform * segment.CurrentPosition;
					Vector2 bounds = collider.HalfExtents + new Vector2(_ropeWidth, _ropeWidth);
					
					float overlapX = bounds.X - Mathf.Abs(localPos.X);
					float overlapY = bounds.Y - Mathf.Abs(localPos.Y);
					
					// Inside box, push along the shallowest axis
					if (overlapX > 0 && overlapY > 0)
					{
						if (overlapX < overlapY)
						{
							float signX = localPos.X >= 0 ? 1f : -1f;
							localPos.X += overlapX * signX;
						}
						else
						{
							float signY = localPos.Y >= 0 ? 1f : -1f;
							localPos.Y += overlapY * signY;
						}
						
						// Transform back to original world space
						segment.CurrentPosition = collider.Transform * localPos;
					}
				}
				
			}
		}
	}
	
	
	
	
	
	// Pins a rope segment to a specific position, so it does not move during the simulation.
	private void PinSegment(int index, Vector2 position)
	{
		if (index < 0 || index >= _numRopeSegments) return;
		
		ref RopeSegment segment = ref _ropeSegments[index];
		
		segment.isPinned = true;
		segment.PinnedPosition = position;
		segment.CurrentPosition = position;
		segment.PreviousPosition = position;
	}
	
	
	// Unpins a rope segment, allowing it to move freely during the simulation.
	private void UnpinSegment(int index)
	{
		_ropeSegments[index].isPinned = false;
	}
	
	
	// Sets the pinned position of a rope segment, without changing its pinned state. This allows you to move a pinned segment to a new position without unpinning it.
	private void SetPinnedSegmentPosition(int index, Vector2 position)
	{
		_ropeSegments[index].PinnedPosition = position;
	}
	
	
	
	
	
	// Draws the rope by adding each segment's position to the Line2D node.
	private void DrawRope()
	{
		rope.ClearPoints();
		
		for (int i = 0; i < _numRopeSegments; i++)
		{
			RopeSegment segment = _ropeSegments[i];
			rope.AddPoint(segment.CurrentPosition);
		}
	}
	
	
	// Draws a red bounding box around the rope, to show the area that is checked for collisions with objects.
    public override void _Draw()
    {
		if (_drawBoundingBox)
		{
			DrawRect(_ropeBoundsRect, color:Colors.Red, filled:false, width:1.0f);
		}
    }
	
	
	
	
	
	// Represents a segment of the rope, with its current and previous positions, as well as its pinned position and whether it is pinned or not.
	public struct RopeSegment(Vector2 position)
	{
		public Vector2 CurrentPosition  = position;
		public Vector2 PreviousPosition = position;
		
		public Vector2 PinnedPosition = position;
		public bool	isPinned = false;
	}
	
	
	// Stores data on a collision object, so it doesnt have to be recalculated every frame, which is expensive
	public struct CachedCollider()
	{
		// Type of collision object, used to determine how to check for collisions with the rope segments
		public ColliderType Type;
		
		// Basically all the required movements to transform the object from (0,0) to its current position
		public Transform2D Transform;
		
		// Instead of rotating everything to match the boxes rotation for comparisons, this rotates the box back to 0
		// Multiplying any point by this gives that points position relative to the box, as if the box was at position (0,0) with 0 rotation
		// E.g. box = (500, 300) rope = (500, 310) so it would return (0, 10) because from that perspective the rope is only 10 away
		// Then just multiply by the regular transform to get it back to normal after applying collision movements
		public Transform2D InverseTransform; 
		
		// Half because when comparing if a point is collided, because as above, it is relative to 0,0
		// Just compare the absolute position, if it is less than the half extents it is inside
		// E.g. box = (50, 40) point = (-20, 30) the point is inside because the box goes 50 left to right, and 40 up and down
		// so the absolute is (20, 30) which is less than the box numbers, so it is inside, which is way easier / faster / cheaper to calculate
		public Vector2 HalfExtents;
		
		// Because the circle rotated is the same, it doesnt need the inverse transform
		public float Radius;
	}
	
	
	// Type of collision object, used to determine how to check for collisions with the rope segments
	public enum ColliderType
	{
		Circle,
		Box
	}
	
}
